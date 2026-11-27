namespace RenderApi.Core.Services;

public interface IRenderService
{
    /// <summary>
    /// Compiles and renders a Handlebars text template, merging the supplied
    /// JSON string as the data context.
    /// </summary>
    /// <param name="templateContent">Handlebars template source.</param>
    /// <param name="jsonData">
    ///   JSON object string to bind against the template.
    ///   Pass <c>"{}"</c> or an empty string when no data is needed.
    /// </param>
    /// <returns>The rendered string.</returns>
    /// <exception cref="HandlebarsDotNet.HandlebarsException">
    ///   Thrown when the template contains a syntax error or rendering fails.
    /// </exception>
    string RenderText(string templateContent, string jsonData);

    /// <summary>
    /// Renders the inner template, then wraps the result in the skin template.
    /// The skin uses {{{body}}} as the placeholder for the inner content.
    /// Both templates receive the same JSON data context.
    /// </summary>
    string RenderWithSkin(string templateContent, string skinContent, string jsonData);
}
