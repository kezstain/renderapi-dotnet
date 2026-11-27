using System.Collections.Generic;
using System.Text.Json;

namespace RenderApi.Core.Services;

/// <summary>
/// Evaluates filter expressions against JSON data using a simple query syntax.
///
/// Syntax:
///   .PropertyName          — property access (dot-prefixed)
///   'string value'         — string literal
///   123 / 3.14             — numeric literal
///   true / false           — boolean literal
///
/// Comparison operators:
///   =  !=  >  &lt;  >=  &lt;=
///   ^=  (starts with)   $=  (ends with)   *=  (contains)
///   @=  (in list)        !@= (not in list)
///
/// Logical operators:
///   &amp;  (AND)   |  (OR)
///
/// Grouping:
///   ( expression )
///
/// Examples:
///   .Role='Admin'
///   .Role='Admin'&amp;.Status='Active'
///   (.Role='Admin'|.Role='SuperAdmin')&amp;.Active=true
///   .Name^='John'
///   .Country@='EU Countries'
/// </summary>
public interface IFilterExpressionEvaluator
{
    /// <summary>
    /// Evaluate the expression against the JSON data.
    /// Returns true if the expression matches.
    /// </summary>
    bool IsMatch(JsonElement data, string expression,
        Dictionary<string, HashSet<string>>? lists = null);

    /// <summary>
    /// Validate the syntax of an expression without evaluating it.
    /// Returns null if valid, or an error message if malformed.
    /// </summary>
    string? Validate(string expression);

    /// <summary>
    /// Names of the lists the expression looks up with <c>@=</c> / <c>!@=</c>
    /// (case-insensitive, as list lookups are). Empty for malformed expressions.
    /// </summary>
    IReadOnlyCollection<string> GetReferencedLists(string expression);

    /// <summary>
    /// The expression with every <c>@=</c> / <c>!@=</c> lookup of <paramref name="oldName"/>
    /// (case-insensitive) pointed at <paramref name="newName"/> instead; everything else is
    /// left exactly as written. Malformed expressions are returned unchanged.
    /// </summary>
    string RenameList(string expression, string oldName, string newName);
}
