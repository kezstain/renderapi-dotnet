using System;

namespace RenderApi.Core.Models;

/// <summary>Returned by POST /api/embed-sessions.</summary>
public class EmbedSessionResponse
{
    /// <summary>
    /// Single-use URL to put in the iframe's <c>src</c>. Expires at <see cref="ExpiresAt"/>
    /// and works once — request a new one each time the editor is opened.
    /// </summary>
    public string EmbedUrl { get; set; } = string.Empty;

    /// <summary>When the embed URL stops working if it hasn't been opened (UTC).</summary>
    public DateTime ExpiresAt { get; set; }

    /// <summary>Encoded template ID being edited. For a create session, store this to edit the template later.</summary>
    public string TemplateId { get; set; } = string.Empty;

    /// <summary>True when this session created a new template.</summary>
    public bool CreatedTemplate { get; set; }

    /// <summary>The parent page origin the widget is bound to (it may only be framed there).</summary>
    public string Origin { get; set; } = string.Empty;
}
