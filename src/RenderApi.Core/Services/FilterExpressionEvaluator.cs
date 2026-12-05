using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace RenderApi.Core.Services;

/// <summary>
/// Lightweight filter expression evaluator using System.Text.Json.
/// <c>property operator value</c> comparisons joined with <c>&amp;</c> / <c>|</c> and grouped with
/// parentheses. Properties are dot paths into the JSON — <c>.Plan</c>, <c>.Customer.Tier</c>,
/// <c>.Items[0].Qty</c>. The familiar spellings <c>==</c>, <c>&amp;&amp;</c> and <c>||</c> mean the
/// same as <c>=</c>, <c>&amp;</c> and <c>|</c>.
/// </summary>
public sealed class FilterExpressionEvaluator : IFilterExpressionEvaluator
{
    // ── Public API ──────────────────────────────────────────────────────────────

    public bool IsMatch(JsonElement data, string expression,
        Dictionary<string, HashSet<string>>? lists = null)
    {
        if (string.IsNullOrWhiteSpace(expression)) return false;
        var tokens = Tokenize(expression);
        var parser = new Parser(tokens, data, lists);
        return parser.ParseExpression();
    }

    public string? Validate(string expression)
    {
        if (string.IsNullOrWhiteSpace(expression)) return null;
        try
        {
            var tokens = Tokenize(expression);
            // Parse against an empty object to check syntax
            var empty = JsonDocument.Parse("{}").RootElement;
            var parser = new Parser(tokens, empty, null);
            parser.ParseExpression();
            if (parser.Position < tokens.Count)
                return $"Unexpected token at position {tokens[parser.Position].Position}: '{tokens[parser.Position].Value}'";
            return null;
        }
        catch (FilterExpressionException ex)
        {
            return ex.Message;
        }
    }

    public IReadOnlyCollection<string> GetReferencedLists(string expression)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(expression)) return names;
        try
        {
            var tokens = Tokenize(expression);
            for (int i = 0; i + 1 < tokens.Count; i++)
            {
                if ((tokens[i].Type == TokenType.InList || tokens[i].Type == TokenType.NotInList)
                    && tokens[i + 1].Type == TokenType.StringLiteral)
                    names.Add(tokens[i + 1].Value);
            }
        }
        catch (FilterExpressionException)
        {
            // Malformed expressions can't be evaluated, so they reference nothing
        }
        return names;
    }

    public string RenameList(string expression, string oldName, string newName)
    {
        if (string.IsNullOrWhiteSpace(expression)) return expression;
        List<Token> tokens;
        try { tokens = Tokenize(expression); }
        catch (FilterExpressionException) { return expression; }   // malformed: leave as written

        var quoted = "'" + newName.Replace("\\", "\\\\").Replace("'", "\\'") + "'";
        var sb = new StringBuilder(expression);
        // Back to front so earlier spans keep their positions
        for (int i = tokens.Count - 2; i >= 0; i--)
        {
            var literal = tokens[i + 1];
            if ((tokens[i].Type == TokenType.InList || tokens[i].Type == TokenType.NotInList)
                && literal.Type == TokenType.StringLiteral
                && string.Equals(literal.Value, oldName, StringComparison.OrdinalIgnoreCase))
            {
                sb.Remove(literal.Position, literal.End - literal.Position).Insert(literal.Position, quoted);
            }
        }
        return sb.ToString();
    }

    // ── Token types ─────────────────────────────────────────────────────────────

    private enum TokenType
    {
        Property,       // .FieldName, .Customer.Tier, .Items[0].Qty
        StringLiteral,  // 'value'
        NumberLiteral,  // 123, 3.14
        BoolLiteral,    // true, false
        Eq,             // =
        Neq,            // !=
        Gt,             // >
        Lt,             // <
        Gte,            // >=
        Lte,            // <=
        StartsWith,     // ^=
        EndsWith,       // $=
        Contains,       // *=
        InList,         // @=
        NotInList,      // !@=
        And,            // &
        Or,             // |
        LParen,         // (
        RParen,         // )
    }

    private sealed class Token
    {
        public TokenType Type { get; }
        public string Value { get; }
        public int Position { get; }
        /// <summary>Index just past the token in the source (a string literal's includes its quotes).</summary>
        public int End { get; }

        public Token(TokenType type, string value, int position, int? end = null)
        {
            Type = type;
            Value = value;
            Position = position;
            End = end ?? position + value.Length;
        }
    }

    // ── Tokenizer ───────────────────────────────────────────────────────────────

    private static List<Token> Tokenize(string input)
    {
        var tokens = new List<Token>();
        int i = 0;

        while (i < input.Length)
        {
            char c = input[i];

            // Whitespace — skip
            if (char.IsWhiteSpace(c)) { i++; continue; }

            // Property: a dot path — .Plan, .Customer.Tier, .Items[0].Qty
            if (c == '.')
            {
                int start = i;
                i++; // skip the dot
                while (i < input.Length && (IsIdentifierChar(input[i]) || input[i] is '.' or '[' or ']')) i++;
                var path = input.Substring(start, i - start);
                if (!IsValidPath(path))
                    throw new FilterExpressionException($"Invalid property path '{path}' at position {start}");
                tokens.Add(new Token(TokenType.Property, path, start));
                continue;
            }

            // String literal: 'value'
            if (c == '\'')
            {
                int start = i;
                i++; // skip opening quote
                var sb = new StringBuilder();
                while (i < input.Length && input[i] != '\'')
                {
                    if (input[i] == '\\' && i + 1 < input.Length)
                    {
                        sb.Append(input[i + 1]); // escaped char
                        i += 2;
                    }
                    else
                    {
                        sb.Append(input[i]);
                        i++;
                    }
                }
                if (i >= input.Length)
                    throw new FilterExpressionException($"Unterminated string literal starting at position {start}");
                i++; // skip closing quote
                tokens.Add(new Token(TokenType.StringLiteral, sb.ToString(), start, i));
                continue;
            }

            // Number literal
            if (char.IsDigit(c) || (c == '-' && i + 1 < input.Length && char.IsDigit(input[i + 1])))
            {
                int start = i;
                if (c == '-') i++;
                while (i < input.Length && (char.IsDigit(input[i]) || input[i] == '.')) i++;
                tokens.Add(new Token(TokenType.NumberLiteral, input.Substring(start, i - start), start));
                continue;
            }

            // Boolean literal
            if (i + 4 <= input.Length && input.Substring(i, 4).Equals("true", StringComparison.OrdinalIgnoreCase)
                && (i + 4 >= input.Length || !IsIdentifierChar(input[i + 4])))
            {
                tokens.Add(new Token(TokenType.BoolLiteral, "true", i));
                i += 4;
                continue;
            }
            if (i + 5 <= input.Length && input.Substring(i, 5).Equals("false", StringComparison.OrdinalIgnoreCase)
                && (i + 5 >= input.Length || !IsIdentifierChar(input[i + 5])))
            {
                tokens.Add(new Token(TokenType.BoolLiteral, "false", i));
                i += 5;
                continue;
            }

            // Three-character operators (!@=)
            if (i + 2 < input.Length && input.Substring(i, 3) == "!@=")
            {
                tokens.Add(new Token(TokenType.NotInList, "!@=", i));
                i += 3;
                continue;
            }

            // Two-character operators
            if (i + 1 < input.Length)
            {
                string twoChar = input.Substring(i, 2);
                TokenType? twoCharType = null;
                switch (twoChar)
                {
                    case "!=": twoCharType = TokenType.Neq; break;
                    case "==": twoCharType = TokenType.Eq; break;    // familiar spelling of =
                    case "&&": twoCharType = TokenType.And; break;   // of &
                    case "||": twoCharType = TokenType.Or; break;    // of |
                    case ">=": twoCharType = TokenType.Gte; break;
                    case "<=": twoCharType = TokenType.Lte; break;
                    case "^=": twoCharType = TokenType.StartsWith; break;
                    case "$=": twoCharType = TokenType.EndsWith; break;
                    case "*=": twoCharType = TokenType.Contains; break;
                    case "@=": twoCharType = TokenType.InList; break;
                }
                if (twoCharType.HasValue)
                {
                    tokens.Add(new Token(twoCharType.Value, twoChar, i));
                    i += 2;
                    continue;
                }
            }

            // Single-character operators
            TokenType? singleType = null;
            switch (c)
            {
                case '=': singleType = TokenType.Eq; break;
                case '>': singleType = TokenType.Gt; break;
                case '<': singleType = TokenType.Lt; break;
                case '&': singleType = TokenType.And; break;
                case '|': singleType = TokenType.Or; break;
                case '(': singleType = TokenType.LParen; break;
                case ')': singleType = TokenType.RParen; break;
            }
            if (singleType.HasValue)
            {
                tokens.Add(new Token(singleType.Value, c.ToString(), i));
                i++;
                continue;
            }

            throw new FilterExpressionException($"Unexpected character '{c}' at position {i}");
        }

        return tokens;
    }

    private static bool IsIdentifierChar(char c) =>
        char.IsLetterOrDigit(c) || c == '_';

    /// <summary>".Name" then any of ".Name" / "[n]" — no empty segments, indexers are numbers.</summary>
    private static bool IsValidPath(string path) => PathSegments(path) != null;

    /// <summary>A property path in filter syntax (<c>.CustomerId</c>, <c>.Customer.Email</c>, <c>.Items[0].Sku</c>).</summary>
    internal static bool IsValidPropertyPath(string path) => PathSegments(path) != null;

    /// <summary>The element at <paramref name="path"/> in <paramref name="data"/>; false when the path is malformed or missing.</summary>
    internal static bool TryResolveElement(JsonElement data, string path, out JsonElement value)
    {
        value = data;
        var segments = PathSegments(path);
        if (segments == null) return false;
        foreach (var segment in segments)
        {
            if (segment is string name)
            {
                if (value.ValueKind != JsonValueKind.Object || !value.TryGetProperty(name, out value)) return false;
            }
            else
            {
                var index = (int)segment;
                if (value.ValueKind != JsonValueKind.Array || index >= value.GetArrayLength()) return false;
                value = value[index];
            }
        }
        return true;
    }

    /// <summary>Splits ".Customer.Items[0].Qty" into Customer, Items, [0], Qty (indexes as ints), or null when malformed.</summary>
    private static List<object>? PathSegments(string path)
    {
        var segments = new List<object>();
        int i = 0;
        while (i < path.Length)
        {
            if (path[i] == '.')
            {
                int start = ++i;
                while (i < path.Length && IsIdentifierChar(path[i])) i++;
                if (i == start) return null;
                segments.Add(path.Substring(start, i - start));
            }
            else if (path[i] == '[')
            {
                int start = ++i;
                while (i < path.Length && char.IsDigit(path[i])) i++;
                if (i == start || i >= path.Length || path[i] != ']') return null;
                segments.Add(int.Parse(path.Substring(start, i - start), CultureInfo.InvariantCulture));
                i++; // skip ]
            }
            else return null;
        }
        return segments.Count > 0 && segments[0] is string ? segments : null;
    }

    // ── Parser + Evaluator (recursive descent) ──────────────────────────────────

    private sealed class Parser
    {
        private readonly List<Token> _tokens;
        private readonly JsonElement _data;
        private readonly Dictionary<string, HashSet<string>>? _lists;

        public int Position { get; private set; }

        public Parser(List<Token> tokens, JsonElement data,
            Dictionary<string, HashSet<string>>? lists)
        {
            _tokens = tokens;
            _data = data;
            _lists = lists;
        }

        // expression → orExpr
        public bool ParseExpression() => ParseOr();

        // orExpr → andExpr ('|' andExpr)*
        private bool ParseOr()
        {
            bool result = ParseAnd();
            while (Peek()?.Type == TokenType.Or)
            {
                Advance(); // consume '|'
                bool right = ParseAnd();
                result = result || right;
            }
            return result;
        }

        // andExpr → comparison ('&' comparison)*
        private bool ParseAnd()
        {
            bool result = ParseComparison();
            while (Peek()?.Type == TokenType.And)
            {
                Advance(); // consume '&'
                bool right = ParseComparison();
                result = result && right;
            }
            return result;
        }

        // comparison → '(' expression ')' | operand operator operand
        private bool ParseComparison()
        {
            // Grouped expression
            if (Peek()?.Type == TokenType.LParen)
            {
                Advance(); // consume '('
                bool result = ParseExpression();
                Expect(TokenType.RParen, "Expected closing ')'");
                return result;
            }

            // operand operator operand
            var left = ParseOperand();
            var op = Peek();
            if (op == null || !IsComparisonOperator(op.Type))
                throw new FilterExpressionException(
                    $"Expected comparison operator at position {(op?.Position ?? (_tokens.Count > 0 ? _tokens[_tokens.Count - 1].Position : 0))}");

            Advance(); // consume operator
            var right = ParseOperand();

            // Handle list operators
            if (op.Type == TokenType.InList || op.Type == TokenType.NotInList)
                return EvaluateListComparison(left, op.Type, right);

            return EvaluateComparison(left, op.Type, right);
        }

        // operand → property | stringLiteral | numberLiteral | boolLiteral
        private object? ParseOperand()
        {
            var token = Peek();
            if (token == null)
                throw new FilterExpressionException("Unexpected end of expression, expected an operand");

            switch (token.Type)
            {
                case TokenType.Property:
                    Advance();
                    return ResolveProperty(token.Value);

                case TokenType.StringLiteral:
                    Advance();
                    return token.Value;

                case TokenType.NumberLiteral:
                    Advance();
                    if (double.TryParse(token.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out var num))
                        return num;
                    throw new FilterExpressionException($"Invalid number '{token.Value}' at position {token.Position}");

                case TokenType.BoolLiteral:
                    Advance();
                    return token.Value.Equals("true", StringComparison.OrdinalIgnoreCase);

                default:
                    throw new FilterExpressionException(
                        $"Expected an operand at position {token.Position}, got '{token.Value}'");
            }
        }

        // ── Helpers ─────────────────────────────────────────────────────────────

        private Token? Peek() => Position < _tokens.Count ? _tokens[Position] : null;

        private Token Advance()
        {
            if (Position >= _tokens.Count)
                throw new FilterExpressionException("Unexpected end of expression");
            return _tokens[Position++];
        }

        private void Expect(TokenType type, string errorMessage)
        {
            var token = Peek();
            if (token?.Type != type)
                throw new FilterExpressionException(
                    $"{errorMessage} at position {(token?.Position ?? (_tokens.Count > 0 ? _tokens[_tokens.Count - 1].Position : 0))}");
            Advance();
        }

        private static bool IsComparisonOperator(TokenType type)
        {
            switch (type)
            {
                case TokenType.Eq:
                case TokenType.Neq:
                case TokenType.Gt:
                case TokenType.Lt:
                case TokenType.Gte:
                case TokenType.Lte:
                case TokenType.StartsWith:
                case TokenType.EndsWith:
                case TokenType.Contains:
                case TokenType.InList:
                case TokenType.NotInList:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>Resolve a dot path (.Plan, .Customer.Tier, .Items[0].Qty) from the JSON data; missing = null.</summary>
        private object? ResolveProperty(string path)
        {
            var prop = _data;
            foreach (var segment in PathSegments(path)!)
            {
                if (segment is string name)
                {
                    if (prop.ValueKind != JsonValueKind.Object || !prop.TryGetProperty(name, out prop)) return null;
                }
                else
                {
                    var index = (int)segment;
                    if (prop.ValueKind != JsonValueKind.Array || index >= prop.GetArrayLength()) return null;
                    prop = prop[index];
                }
            }

            return prop.ValueKind switch
            {
                JsonValueKind.String => prop.GetString(),
                JsonValueKind.Number => prop.GetDouble(),
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                JsonValueKind.Null => null,
                _ => prop.GetRawText() // arrays/objects → raw string for equality check
            };
        }

        /// <summary>Evaluate In List / Not In List operators.</summary>
        private bool EvaluateListComparison(object? left, TokenType op, object? right)
        {
            var propertyValue = left?.ToString();
            var listName = right?.ToString();

            if (propertyValue == null || listName == null)
                return op == TokenType.NotInList;

            if (_lists == null || !_lists.TryGetValue(listName, out var listValues))
                return op == TokenType.NotInList; // unknown list → not in list

            bool isInList = listValues.Contains(propertyValue);
            return op == TokenType.InList ? isInList : !isInList;
        }

        /// <summary>Compare two resolved operand values.</summary>
        private static bool EvaluateComparison(object? left, TokenType op, object? right)
        {
            // Null handling
            if (left == null && right == null) return op == TokenType.Eq;
            if (left == null || right == null) return op == TokenType.Neq;

            // String comparisons (case-insensitive)
            var leftStr = left.ToString()!;
            var rightStr = right.ToString()!;

            switch (op)
            {
                case TokenType.StartsWith:
                    return leftStr.StartsWith(rightStr, StringComparison.OrdinalIgnoreCase);
                case TokenType.EndsWith:
                    return leftStr.EndsWith(rightStr, StringComparison.OrdinalIgnoreCase);
                case TokenType.Contains:
                    return leftStr.IndexOf(rightStr, StringComparison.OrdinalIgnoreCase) >= 0;
            }

            // Numeric comparison if both sides are numbers
            if (left is double leftNum && right is double rightNum)
            {
                return op switch
                {
                    TokenType.Eq  => Math.Abs(leftNum - rightNum) < 0.0001,
                    TokenType.Neq => Math.Abs(leftNum - rightNum) >= 0.0001,
                    TokenType.Gt  => leftNum > rightNum,
                    TokenType.Lt  => leftNum < rightNum,
                    TokenType.Gte => leftNum >= rightNum,
                    TokenType.Lte => leftNum <= rightNum,
                    _ => false
                };
            }

            // Try numeric comparison if one side is a number and the other is a parseable string
            if ((left is double || right is double)
                && double.TryParse(leftStr, NumberStyles.Any, CultureInfo.InvariantCulture, out var l)
                && double.TryParse(rightStr, NumberStyles.Any, CultureInfo.InvariantCulture, out var r))
            {
                return op switch
                {
                    TokenType.Eq  => Math.Abs(l - r) < 0.0001,
                    TokenType.Neq => Math.Abs(l - r) >= 0.0001,
                    TokenType.Gt  => l > r,
                    TokenType.Lt  => l < r,
                    TokenType.Gte => l >= r,
                    TokenType.Lte => l <= r,
                    _ => false
                };
            }

            // Boolean comparison
            if (left is bool leftBool && right is bool rightBool)
            {
                return op switch
                {
                    TokenType.Eq  => leftBool == rightBool,
                    TokenType.Neq => leftBool != rightBool,
                    _ => false
                };
            }

            // Fallback: case-insensitive string comparison
            int cmp = string.Compare(leftStr, rightStr, StringComparison.OrdinalIgnoreCase);
            return op switch
            {
                TokenType.Eq  => cmp == 0,
                TokenType.Neq => cmp != 0,
                TokenType.Gt  => cmp > 0,
                TokenType.Lt  => cmp < 0,
                TokenType.Gte => cmp >= 0,
                TokenType.Lte => cmp <= 0,
                _ => false
            };
        }
    }
}

/// <summary>Thrown when a filter expression has invalid syntax.</summary>
public sealed class FilterExpressionException : Exception
{
    public FilterExpressionException(string message) : base(message) { }
}
