namespace RenderApi.Core.Models;

/// <summary>
/// Identifies where a template render was performed.
/// </summary>
public enum RenderSource
{
    /// <summary>Rendered server-side via direct API call against a stored template.</summary>
    Api = 0,

    /// <summary>Rendered locally via the RenderApi.Client NuGet package.</summary>
    Client = 1,

    /// <summary>Stateless API render where the PDF/template was supplied inline — not a stored template.</summary>
    ApiExpress = 2
}
