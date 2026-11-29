using System;
using System.Collections.Generic;

namespace RenderApi.Core.Models;

/// <summary>
/// A skin with its draft, live content, version history and the templates using it, from
/// <c>GET /api/skins/{id}</c> and the skin management endpoints.
/// </summary>
public class SkinApiDetail
{
    /// <summary>Encoded skin ID (pass as <c>skinId</c> to assign it to a text template).</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Skin name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>The draft HTML (what the next publish makes live). <c>{{{body}}}</c> marks where the template's output goes.</summary>
    public string DraftContent { get; set; } = string.Empty;

    /// <summary>The live HTML, or null when the skin isn't published.</summary>
    public string? PublishedContent { get; set; }

    /// <summary>True when a published version is live.</summary>
    public bool IsPublished { get; set; }

    /// <summary>True when the draft differs from the live version.</summary>
    public bool HasDraftChanges { get; set; }

    /// <summary>The live version's ID, or null.</summary>
    public int? PublishedVersionId { get; set; }

    /// <summary>When the live version was published (UTC), or null.</summary>
    public DateTime? PublishedAt { get; set; }

    /// <summary>Creation timestamp (UTC).</summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>Last modification timestamp (UTC).</summary>
    public DateTime UpdatedAt { get; set; }

    /// <summary>Published versions, newest first. Revert to one with <c>POST /api/skins/{id}/revert</c>.</summary>
    public List<SkinApiVersion> Versions { get; set; } = new List<SkinApiVersion>();

    /// <summary>Template alternatives that use the skin, in their draft or live version.</summary>
    public List<SkinApiUsage> UsedBy { get; set; } = new List<SkinApiUsage>();
}

/// <summary>One published version of a skin.</summary>
public class SkinApiVersion
{
    /// <summary>Version ID.</summary>
    public int Id { get; set; }

    /// <summary>When it was published (UTC).</summary>
    public DateTime? PublishedAt { get; set; }

    /// <summary>Who published it: a portal user's name, or null when it was published through the API.</summary>
    public string? PublishedBy { get; set; }

    /// <summary>True for the version that's live now.</summary>
    public bool IsLive { get; set; }

    /// <summary>The HTML of this version.</summary>
    public string Content { get; set; } = string.Empty;
}

/// <summary>A template (alternative) that uses a skin.</summary>
public class SkinApiUsage
{
    /// <summary>Encoded template ID.</summary>
    public string TemplateId { get; set; } = string.Empty;

    /// <summary>Template name.</summary>
    public string TemplateName { get; set; } = string.Empty;

    /// <summary>The alternative's name, or null for the default.</summary>
    public string? AlternativeName { get; set; }

    /// <summary>True when the template's draft uses the skin.</summary>
    public bool InDraft { get; set; }

    /// <summary>True when the template's published version renders with it.</summary>
    public bool IsLive { get; set; }
}

/// <summary>Create a skin with <c>POST /api/skins</c>.</summary>
public class CreateSkinRequest
{
    /// <summary>Skin name (≤ 100 characters).</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>The HTML (Handlebars), with <c>{{{body}}}</c> where the template's output goes.</summary>
    public string Content { get; set; } = string.Empty;

    /// <summary>Publish straight away, so templates can use it (otherwise it's a draft).</summary>
    public bool Publish { get; set; }
}

/// <summary>Change a skin's draft with <c>PUT /api/skins/{id}</c>. Leave a property out (null) to keep it.</summary>
public class UpdateSkinRequest
{
    /// <summary>New name (≤ 100 characters).</summary>
    public string? Name { get; set; }

    /// <summary>New draft HTML. Publish to make it live.</summary>
    public string? Content { get; set; }
}

/// <summary>Assign a skin to a text template's alternatives with <c>PUT /api/templates/{id}/skin</c>.</summary>
public class AssignSkinRequest
{
    /// <summary>A published skin's ID, or null / "" to remove the skin.</summary>
    public string? SkinId { get; set; }

    /// <summary>The alternative to change (by ID). Leave out for the default alternative.</summary>
    public int? AlternativeId { get; set; }

    /// <summary>True to set every alternative (then <see cref="AlternativeId"/> must be left out).</summary>
    public bool AllAlternatives { get; set; }
}
