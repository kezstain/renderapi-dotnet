using System.Collections.Generic;

namespace RenderApi.Core.Models;

/// <summary>Create a filter list (<c>POST /api/filterlists</c>).</summary>
public class CreateFilterListRequest
{
    /// <summary>The list's name (≤ 100 characters, unique in the company), as filters look it up: <c>.Email @= 'VIP customers'</c>.</summary>
    public string Name { get; set; } = "";

    /// <summary>The values. Trimmed; blanks and repeats (ignoring case) are dropped. At most 10,000, each ≤ 200 characters.</summary>
    public List<string> Items { get; set; } = new List<string>();
}

/// <summary>
/// Change a filter list (<c>PUT /api/filterlists/{id}</c>). Leave a property out (null) to keep it.
/// Takes effect on live renders at once — lists aren't versioned.
/// </summary>
public class UpdateFilterListRequest
{
    /// <summary>A new name. Filters that look the list up by its old name are rewritten to match.</summary>
    public string? Name { get; set; }

    /// <summary>Replaces all the values (a full sync). [] empties the list.</summary>
    public List<string>? Items { get; set; }
}

/// <summary>Add and remove values without sending the whole list (<c>POST /api/filterlists/{id}/items</c>).</summary>
public class ChangeFilterListItemsRequest
{
    /// <summary>Values to add; ones already there (ignoring case) are skipped.</summary>
    public List<string>? Add { get; set; }

    /// <summary>Values to remove (ignoring case); ones not there are skipped. Applied after <see cref="Add"/>.</summary>
    public List<string>? Remove { get; set; }
}
