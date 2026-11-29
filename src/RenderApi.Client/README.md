# RenderApi.Client

.NET client for the [Render API](https://renderapi.com): render PDF, text/email and
boolean templates from JSON, with alternatives and filter expressions for A/B testing
and audience targeting.

- **Text and boolean templates** render **locally** from a cached template bundle — no API
  round trip per render, and local renders don't count towards your plan's render
  allowance. Prefer the API? Set `RenderLocally = false`.
- **PDF templates** always render via the API.

Targets .NET 8 and .NET 10.

## Install

```bash
dotnet add package RenderApi.Client
```

## Configure

```csharp
builder.Services.AddRenderApiClient(options =>
{
    options.BaseUrl = "https://renderapi.com";
    options.ApiKey  = builder.Configuration["RenderApi:ApiKey"]!; // keep keys out of source
});
```

Or bind from configuration: `builder.Services.AddRenderApiClient(builder.Configuration.GetSection("RenderApi"));`

| Option | Default | |
|---|---|---|
| `BaseUrl` | — | The Render API host. |
| `ApiKey` | — | Create one on the portal's **API Keys** page. Server-side only. |
| `RenderLocally` | `true` | `false` renders text/boolean templates via the API on every call. |
| `CacheDuration` | 5 min | How long a template bundle is reused with no network call at all. After that the client makes one small "has it changed?" request and downloads again only if it has. If the API can't be reached, the last good copy keeps rendering. |
| `UseDraft` | `false` | Render draft content instead of the published version. |
| `EnableUsageReporting` | `false` | Report local render counts to your portal's usage dashboard. |
| `UsageReportInterval` | 5 min | How often usage reports are sent. |
| `AcceptAnyServerCertificate` | `false` | Local development against a self-signed `https://localhost` only. |

## Use

```csharp
public class OrderMailer(IRenderApiClient renderApi)
{
    public async Task SendAsync(Order order)
    {
        var json = JsonSerializer.Serialize(order);

        // Text / email — the alternative whose filter matches the data wins
        string body = await renderApi.RenderAsync("gfwmcbiv", json);

        // Boolean decision
        var decision = await renderApi.EvaluateAsync("5pmw8cn0", json);
        if (decision.Result) { /* decision.MatchedRule names the rule that matched */ }

        // PDF
        byte[] pdf = await renderApi.RenderPdfAsync("eNn1pTmZ", json);
    }
}
```

Template ids are the short ids shown in the portal (or from `ListTemplatesAsync()`).

Also available: `RenderPdfExpressAsync` / `RenderPdfExpressCombinedAsync` (fill an uploaded
PDF without storing a template), `CreateEmbedSessionAsync` (embeddable template editor),
`ListTemplatesAsync`, `GetTemplateBundleAsync`, `ListSkinsAsync`, `GetPdfFormFieldsAsync`, `ListModelsAsync` / `GetModelAsync` (shared models
and their example test cases) and `InvalidateCache`.

With an API key that has **Allow template management**: skin management — `CreateSkinAsync`,
`UpdateSkinAsync`, `PublishSkinAsync`, `UnpublishSkinAsync`, `RevertSkinAsync`, `DeleteSkinAsync`,
`GetSkinAsync` — and `AssignSkinAsync` to put a skin on a text template; PDF templates —
`CreatePdfTemplateAsync`, `GetTemplateLayoutAsync`, `SetTemplateLayoutAsync`, `ReplaceTemplatePdfAsync`,
`PublishTemplateAsync`, `UnpublishTemplateAsync`, `DeleteTemplateAsync`.

**Versions:** every publish is a version. `ListTemplateVersionsAsync` lists them and
`RenderPdfAsync(id, json, new PdfRenderOptions { VersionId = id })` renders one exactly as it was
published — keep the version id with a document someone has seen, and the final copy matches it.

**Filter expressions in the browser:** `js/filter-expression.js` in this repository is the same
language in JavaScript, for showing or hiding parts of a form as the user types. Check again on the
server with `FilterExpressionEvaluator`.

Failed API calls throw `RenderApiClientException` (with `StatusCode` when the API answered).

Full API reference: the **API Keys** page in your portal links to the interactive docs and
the OpenAPI definition.
