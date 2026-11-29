/*!
 * Render API filter expressions, in JavaScript. MIT licence.
 *
 * The same language as RenderApi.Core's FilterExpressionEvaluator (C#), for checking
 * conditions in the browser as a user types — e.g. showing a form field only when
 * ".Answers.HasPartner = true". Anything that matters must be checked again on the server
 * with the C# evaluator. Both are tested against tests/filter-expression-cases.json.
 *
 *   .Path operator value   joined with & / | (also && / ||), grouped with ( )
 *   paths:      .Plan  .Customer.Tier  .Items[0].Qty     (missing anywhere = null)
 *   operators:  =  ==  !=  >  <  >=  <=  ^= (starts with)  $= (ends with)  *= (contains)
 *               @= 'ListName' (in list)  !@= 'ListName' (not in list)
 *   values:     'text' (\' escapes)  123  -4.5  true  false
 *
 * Text comparisons ignore case. Numbers compare as numbers, also when one side is text that
 * reads as a number ("12", "1,250.50").
 *
 * Usage:  FilterExpression.isMatch(data, ".Total > 100", { VipEmails: ["a@b.com"] })
 *         FilterExpression.validate(".Total >")  → error message, or null when valid
 * Browser: window.RenderApiFilterExpression. Node / bundlers: require("./filter-expression.js").
 */
(function (root, factory) {
    if (typeof module === "object" && module.exports) module.exports = factory();
    else root.RenderApiFilterExpression = factory();
})(typeof self !== "undefined" ? self : this, function () {
    "use strict";

    class FilterExpressionError extends Error {
        constructor(message) { super(message); this.name = "FilterExpressionError"; }
    }

    const T = {
        Property: "Property", String: "String", Number: "Number", Bool: "Bool",
        Eq: "Eq", Neq: "Neq", Gt: "Gt", Lt: "Lt", Gte: "Gte", Lte: "Lte",
        StartsWith: "StartsWith", EndsWith: "EndsWith", Contains: "Contains",
        InList: "InList", NotInList: "NotInList", And: "And", Or: "Or", LParen: "LParen", RParen: "RParen"
    };

    const TWO_CHAR = {
        "!=": T.Neq, "==": T.Eq, "&&": T.And, "||": T.Or, ">=": T.Gte, "<=": T.Lte,
        "^=": T.StartsWith, "$=": T.EndsWith, "*=": T.Contains, "@=": T.InList
    };
    const ONE_CHAR = { "=": T.Eq, ">": T.Gt, "<": T.Lt, "&": T.And, "|": T.Or, "(": T.LParen, ")": T.RParen };
    const COMPARISONS = new Set([T.Eq, T.Neq, T.Gt, T.Lt, T.Gte, T.Lte, T.StartsWith, T.EndsWith, T.Contains, T.InList, T.NotInList]);

    const isWhiteSpace = c => /\s/.test(c);
    const isDigit = c => /\p{Nd}/u.test(c);
    const isIdentifierChar = c => /[\p{L}\p{Nd}_]/u.test(c);

    // ── Tokenizer ────────────────────────────────────────────────────────────

    function tokenize(input) {
        const tokens = [];
        let i = 0;
        while (i < input.length) {
            const c = input[i];

            if (isWhiteSpace(c)) { i++; continue; }

            if (c === ".") {
                const start = i++;
                while (i < input.length && (isIdentifierChar(input[i]) || input[i] === "." || input[i] === "[" || input[i] === "]")) i++;
                const path = input.substring(start, i);
                if (pathSegments(path) === null)
                    throw new FilterExpressionError(`Invalid property path '${path}' at position ${start}`);
                tokens.push({ type: T.Property, value: path, position: start });
                continue;
            }

            if (c === "'") {
                const start = i++;
                let text = "";
                while (i < input.length && input[i] !== "'") {
                    if (input[i] === "\\" && i + 1 < input.length) { text += input[i + 1]; i += 2; }
                    else { text += input[i]; i++; }
                }
                if (i >= input.length)
                    throw new FilterExpressionError(`Unterminated string literal starting at position ${start}`);
                i++;
                tokens.push({ type: T.String, value: text, position: start });
                continue;
            }

            if (isDigit(c) || (c === "-" && i + 1 < input.length && isDigit(input[i + 1]))) {
                const start = i;
                if (c === "-") i++;
                while (i < input.length && (isDigit(input[i]) || input[i] === ".")) i++;
                tokens.push({ type: T.Number, value: input.substring(start, i), position: start });
                continue;
            }

            const word = (w) => input.substr(i, w.length).toLowerCase() === w
                && (i + w.length >= input.length || !isIdentifierChar(input[i + w.length]));
            if (word("true")) { tokens.push({ type: T.Bool, value: "true", position: i }); i += 4; continue; }
            if (word("false")) { tokens.push({ type: T.Bool, value: "false", position: i }); i += 5; continue; }

            if (input.substr(i, 3) === "!@=") { tokens.push({ type: T.NotInList, value: "!@=", position: i }); i += 3; continue; }

            const two = input.substr(i, 2);
            if (two.length === 2 && TWO_CHAR[two]) { tokens.push({ type: TWO_CHAR[two], value: two, position: i }); i += 2; continue; }

            if (ONE_CHAR[c]) { tokens.push({ type: ONE_CHAR[c], value: c, position: i }); i++; continue; }

            throw new FilterExpressionError(`Unexpected character '${c}' at position ${i}`);
        }
        return tokens;
    }

    /** ".Customer.Items[0].Qty" → ["Customer", "Items", 0, "Qty"], or null when malformed. */
    function pathSegments(path) {
        const segments = [];
        let i = 0;
        while (i < path.length) {
            if (path[i] === ".") {
                const start = ++i;
                while (i < path.length && isIdentifierChar(path[i])) i++;
                if (i === start) return null;
                segments.push(path.substring(start, i));
            } else if (path[i] === "[") {
                const start = ++i;
                while (i < path.length && /[0-9]/.test(path[i])) i++;
                if (i === start || i >= path.length || path[i] !== "]") return null;
                segments.push(parseInt(path.substring(start, i), 10));
                i++;
            } else return null;
        }
        return segments.length > 0 && typeof segments[0] === "string" ? segments : null;
    }

    // ── Values ───────────────────────────────────────────────────────────────

    /**
     * Reads text as a number the way .NET's double.TryParse(NumberStyles.Any, invariant) does:
     * surrounding spaces, a leading or trailing sign, (parentheses) for negative, thousands
     * commas, a decimal point, an exponent, Infinity / NaN. null when it isn't a number.
     */
    function parseNumber(text) {
        let s = String(text).trim();
        if (/^[+-]?(infinity|∞)$/i.test(s)) return s.startsWith("-") ? -Infinity : Infinity;
        if (/^[+-]?nan$/i.test(s)) return NaN;
        let negative = false;
        if (s.startsWith("(") && s.endsWith(")")) { negative = true; s = s.slice(1, -1).trim(); }
        s = s.replace(/^¤\s*|\s*¤$/g, "");
        if (/^[+-]/.test(s)) { negative = negative !== (s[0] === "-"); s = s.slice(1).trim(); }
        else if (/[+-]$/.test(s)) { negative = negative !== s.endsWith("-"); s = s.slice(0, -1).trim(); }
        s = s.replace(/^¤\s*|\s*¤$/g, "");
        if (!/^(\d[\d,]*(\.\d*)?|\.\d+)([eE][+-]?\d+)?$/.test(s)) return null;
        const n = Number(s.replace(/,/g, ""));
        return negative ? -n : n;
    }

    /** .NET's ToString of a value: True / False for booleans. */
    function asText(value) {
        if (typeof value === "boolean") return value ? "True" : "False";
        return String(value);
    }

    /** Upper-cases each character on its own, like .NET's OrdinalIgnoreCase. */
    function fold(text) {
        let out = "";
        for (let i = 0; i < text.length; i++) {
            const u = text[i].toUpperCase();
            out += u.length === 1 ? u : text[i];
        }
        return out;
    }

    function resolve(data, path) {
        let value = data;
        for (const segment of pathSegments(path)) {
            if (typeof segment === "string") {
                if (value === null || typeof value !== "object" || Array.isArray(value)
                    || !Object.prototype.hasOwnProperty.call(value, segment)) return null;
                value = value[segment];
            } else {
                if (!Array.isArray(value) || segment >= value.length) return null;
                value = value[segment];
            }
        }
        if (value === undefined || value === null) return null;
        if (typeof value === "string" || typeof value === "number" || typeof value === "boolean") return value;
        return JSON.stringify(value);   // arrays / objects compare as their JSON text
    }

    function compare(left, op, right) {
        if (left === null && right === null) return op === T.Eq;
        if (left === null || right === null) return op === T.Neq;

        const l = asText(left), r = asText(right);
        if (op === T.StartsWith) return fold(l).startsWith(fold(r));
        if (op === T.EndsWith) return fold(l).endsWith(fold(r));
        if (op === T.Contains) return fold(l).indexOf(fold(r)) >= 0;

        const numeric = (a, b) => {
            switch (op) {
                case T.Eq: return Math.abs(a - b) < 0.0001;
                case T.Neq: return Math.abs(a - b) >= 0.0001;
                case T.Gt: return a > b;
                case T.Lt: return a < b;
                case T.Gte: return a >= b;
                case T.Lte: return a <= b;
                default: return false;
            }
        };
        if (typeof left === "number" && typeof right === "number") return numeric(left, right);
        if (typeof left === "number" || typeof right === "number") {
            const a = parseNumber(l), b = parseNumber(r);
            if (a !== null && b !== null) return numeric(a, b);
        }

        if (typeof left === "boolean" && typeof right === "boolean") {
            if (op === T.Eq) return left === right;
            if (op === T.Neq) return left !== right;
            return false;
        }

        const fl = fold(l), fr = fold(r);
        const cmp = fl < fr ? -1 : fl > fr ? 1 : 0;
        switch (op) {
            case T.Eq: return cmp === 0;
            case T.Neq: return cmp !== 0;
            case T.Gt: return cmp > 0;
            case T.Lt: return cmp < 0;
            case T.Gte: return cmp >= 0;
            case T.Lte: return cmp <= 0;
            default: return false;
        }
    }

    /** { ListName: [items] } (or a Map) → Map of folded name → Set of folded items. */
    function listLookup(lists) {
        const lookup = new Map();
        if (!lists) return lookup;
        const entries = lists instanceof Map ? lists.entries() : Object.entries(lists);
        for (const [name, items] of entries)
            lookup.set(fold(String(name)), new Set(Array.from(items || [], item => fold(String(item)))));
        return lookup;
    }

    // ── Parser + evaluator (recursive descent) ───────────────────────────────

    class Parser {
        constructor(tokens, data, lists) {
            this.tokens = tokens; this.data = data; this.lists = lists; this.position = 0;
        }

        peek() { return this.position < this.tokens.length ? this.tokens[this.position] : null; }

        advance() {
            if (this.position >= this.tokens.length) throw new FilterExpressionError("Unexpected end of expression");
            return this.tokens[this.position++];
        }

        lastPosition(token) {
            return token ? token.position : (this.tokens.length > 0 ? this.tokens[this.tokens.length - 1].position : 0);
        }

        parseExpression() { return this.parseOr(); }

        parseOr() {
            let result = this.parseAnd();
            while (this.peek()?.type === T.Or) {
                this.advance();
                const right = this.parseAnd();
                result = result || right;
            }
            return result;
        }

        parseAnd() {
            let result = this.parseComparison();
            while (this.peek()?.type === T.And) {
                this.advance();
                const right = this.parseComparison();
                result = result && right;
            }
            return result;
        }

        parseComparison() {
            if (this.peek()?.type === T.LParen) {
                this.advance();
                const result = this.parseExpression();
                const close = this.peek();
                if (close?.type !== T.RParen)
                    throw new FilterExpressionError(`Expected closing ')' at position ${this.lastPosition(close)}`);
                this.advance();
                return result;
            }

            const left = this.parseOperand();
            const op = this.peek();
            if (!op || !COMPARISONS.has(op.type))
                throw new FilterExpressionError(`Expected comparison operator at position ${this.lastPosition(op)}`);
            this.advance();
            const right = this.parseOperand();

            if (op.type === T.InList || op.type === T.NotInList) {
                const notIn = op.type === T.NotInList;
                if (left === null || right === null) return notIn;
                const items = this.lists.get(fold(asText(right)));
                if (!items) return notIn;
                return items.has(fold(asText(left))) !== notIn;
            }
            return compare(left, op.type, right);
        }

        parseOperand() {
            const token = this.peek();
            if (!token) throw new FilterExpressionError("Unexpected end of expression, expected an operand");
            switch (token.type) {
                case T.Property: this.advance(); return resolve(this.data, token.value);
                case T.String: this.advance(); return token.value;
                case T.Number: {
                    this.advance();
                    const n = parseNumber(token.value);
                    if (n === null) throw new FilterExpressionError(`Invalid number '${token.value}' at position ${token.position}`);
                    return n;
                }
                case T.Bool: this.advance(); return token.value === "true";
                default:
                    throw new FilterExpressionError(`Expected an operand at position ${token.position}, got '${token.value}'`);
            }
        }
    }

    // ── Public API ───────────────────────────────────────────────────────────

    /**
     * True when `data` (a parsed JSON object) matches `expression`. Throws FilterExpressionError
     * for invalid syntax — call validate() first for expressions people type.
     * `lists`: named lists for @= / !@=, as { Name: [items] } or a Map.
     */
    function isMatch(data, expression, lists) {
        if (expression == null || String(expression).trim() === "") return false;
        const parser = new Parser(tokenize(String(expression)), data ?? {}, listLookup(lists));
        return parser.parseExpression();
    }

    /** An error message for invalid syntax, or null when the expression is valid (or empty). */
    function validate(expression) {
        if (expression == null || String(expression).trim() === "") return null;
        try {
            const tokens = tokenize(String(expression));
            const parser = new Parser(tokens, {}, new Map());
            parser.parseExpression();
            if (parser.position < tokens.length) {
                const t = tokens[parser.position];
                return `Unexpected token at position ${t.position}: '${t.value}'`;
            }
            return null;
        } catch (e) {
            if (e instanceof FilterExpressionError) return e.message;
            throw e;
        }
    }

    /** The list names an expression uses with @= / !@= (empty for malformed expressions). */
    function referencedLists(expression) {
        const names = [];
        if (expression == null || String(expression).trim() === "") return names;
        let tokens;
        try { tokens = tokenize(String(expression)); } catch (e) { if (e instanceof FilterExpressionError) return names; throw e; }
        for (let i = 0; i + 1 < tokens.length; i++)
            if ((tokens[i].type === T.InList || tokens[i].type === T.NotInList) && tokens[i + 1].type === T.String
                && !names.some(n => fold(n) === fold(tokens[i + 1].value)))
                names.push(tokens[i + 1].value);
        return names;
    }

    return { isMatch, validate, referencedLists, FilterExpressionError };
});
