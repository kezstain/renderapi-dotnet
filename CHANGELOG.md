# Changelog

## 1.6.0

- Docs: downloading a template bundle for local rendering now counts a tenth of a render against the
  plan (the local renders themselves stay free; the client downloads again only after a change).

- PDF templates designed in Word: `CreateWordTemplateAsync(CreateWordTemplateRequest)` uploads a .docx with
  merge fields (the JSON model is built from them when you don't send one), `ReplaceTemplateWordAsync` swaps
  the document. `TemplateApiDetail.PdfSource` is `"word"` for them.

- Combined renders take pictures: `CombinedRenderItem.Images` (PNG / JPEG as base64 or data: URIs, one page
  each, laid out by `ImageLayout`) and the same on `PdfAttachment`. A request of only pictures makes a PDF too.

- Embed sessions for PDFs designed in HTML: `EmbedTemplateType.HtmlPdf` creates one (the widget opens
  its code editor with a page setup and a PDF preview); existing ones open with `TemplateId`.

- `GetTemplateSchemaAsync(templateId, draft, versionId)`: the template's JSON model as a JSON Schema
  (draft 2020-12), e.g. for an AI model's structured output. `RenderApi.Core.Services.JsonModelSchema`
  makes the same schema from any JSON model.

- `PdfRenderOptions.Strict`: the server checks the data against the template's JSON model and refuses
  it (`RenderApiClientException`, status 400) naming each missing or misshapen field, instead of
  rendering them empty. `RenderApi.Core.Services.JsonModelCheck` is the same check, for your own use.

- `GetTemplateUsageAsync(templateId?, from?, to?)`: renders per template and alternative, with each
  alternative's share — how an A/B test's traffic split (`TemplateUsageReport`; Starter, Growth and Business plans).

- Filter list management: `ListFilterListsAsync`, `GetFilterListAsync`, and with a template-management
  key `CreateFilterListAsync(CreateFilterListRequest)`, `UpdateFilterListAsync(id, UpdateFilterListRequest)`
  (rename / replace all values), `ChangeFilterListItemsAsync(id, ChangeFilterListItemsRequest)` (add /
  remove some) and `DeleteFilterListAsync`. `FilterListApiItem.Id` is new. A change clears the client's
  cached lists, so its local renders use the new values straight away.

- Template management for text, boolean and PDF-designed-in-HTML templates (needs an API key with
  template management): `CreateTemplateAsync(CreateTemplateRequest)` and
  `UpdateTemplateAsync(id, UpdateTemplateRequest)`, with `AlternativeRequest`, `RuleRequest` and
  `TemplatePageSetup` (paper, orientation, margins in mm, header / footer with `{page}` / `{pages}`)
  in `RenderApi.Core.Models`. A PDF designed in HTML is `Type = "pdf", Source = "html"`.
  `TemplateApiDetail.PdfSource` (`"upload"` / `"html"`) and `TemplateApiDetail.PageSetup` show it.

- Which alternative rendered: `RenderWithVariantAsync`, `RenderPdfWithVariantAsync(id, json, options)`
  and `EvaluateWithVariantAsync` return a `RenderOutput<T>` — the output plus `Variant`
  (`RenderVariant`: `AlternativeName`, `IsDefault`, `Version` — a published version id or `"draft"`).
  Log it to record which variant someone saw, e.g. as an exposure in your experiment platform.
  Local renders report it from the cached bundle; server renders from the API's
  `X-RenderApi-Alternative` / `-Default` / `-Version` headers. `Variant` is null from a server
  that doesn't send them yet, and from your own `IRenderApiClient` implementations (the new
  methods have default bodies that wrap the plain ones, so existing fakes still compile).
- `TemplateBundleAlternative.VersionId`: the published template version an alternative's content
  comes from (null in a draft bundle).
- A/B split: local renders and decisions now follow a template's split the way the server does —
  filters first, then alternatives with a share (`TemplateBundleAlternative.Share`) divide everyone
  else by `TemplateBundleResponse.SplitBy`, else the default. The shared rules are public in
  `RenderApi.Core.Services`: `AlternativeSelector` and `TrafficSplit` (the sticky bucket: FNV-1a of
  `templateId + ":" + value`, trimmed and lower-cased, mod 100). `TemplateApiDetail.SplitBy` and
  `TemplateApiAlternative.Share` show a template's split.

## 1.5.0

- Template versions: `GetTemplateAsync` (`TemplateApiDetail.PublishedVersionId`),
  `ListTemplateVersionsAsync`, and `RenderPdfAsync(id, json, new PdfRenderOptions { VersionId = … })`
  to render exactly what was published then, even after later publishes. `CombinedRenderItem.Version`
  does the same in a combined render.
- PDF template management (needs an API key with template management): `CreatePdfTemplateAsync`,
  `GetTemplateLayoutAsync` (the draft's, or a version's), `SetTemplateLayoutAsync`,
  `ReplaceTemplatePdfAsync`, `PublishTemplateAsync`, `UnpublishTemplateAsync`, `DeleteTemplateAsync`,
  with the layout types (`TemplateLayout`, `LayoutBox`, `TemplateLayoutResponse`…) in `RenderApi.Core.Models`.
- `js/filter-expression.js`: filter expressions in JavaScript, for conditions in the browser.
  Tested against the same cases as the C# evaluator (`tests/filter-expression-cases.json`).
- `RenderPdfAsync` failures now carry `RenderApiClientException.StatusCode`.

## 1.4.0

- Skin management (needs an API key with template management): `CreateSkinAsync`,
  `UpdateSkinAsync`, `PublishSkinAsync`, `UnpublishSkinAsync`, `RevertSkinAsync`,
  `DeleteSkinAsync`, `GetSkinAsync` (`SkinApiDetail`: draft and live content, versions, the
  templates using it) and `ListSkinsAsync(includeUnpublished)`.
- `AssignSkinAsync(templateId, AssignSkinRequest)`: set or remove the skin of a text template's
  default alternative, one alternative or all of them.
- `TemplateApiAlternative.SkinId` and `SkinApiItem.IsPublished`.

## 1.3.0

- Watermarks: `PdfWatermark` (text, optional hex colour and opacity) drawn diagonally across every
  page. `RenderPdfAsync`, `RenderPdfExpressAsync` and `RenderPdfExpressCombinedAsync` gain overloads
  taking one; `CombinedRenderRequest.Watermark` marks a whole combined PDF and
  `CombinedRenderItem.Watermark` just one item's pages.

## 1.2.0

- `CombinedRenderRequest.Data`: one shared data model for every template in a combined render.
  An item's own `Data` overrides it (when both are objects, field by field at the top level).

## 1.1.0

- `RenderPdfCombinedAsync`: render PDF templates and ready-made PDFs into one document. Items can
  pick pages (`Pages = "1-3,5"`), and template items can carry `PdfAttachment`s placed before,
  after or inside the rendered template (`AfterPage`).
- Express combined renders: `ExpressRenderItem.Pages`, and `ExpressRenderItem.AsIs(...)` to include
  a PDF without filling it (not counted as a render).

## 1.0.0

First public release.

- Render text, boolean and PDF templates; text and boolean render locally from a cached bundle.
- Template cache: no network call while fresh, a change check after `CacheDuration`, and the
  last good copy keeps rendering when the API can't be reached.
- Express PDF rendering (fill an uploaded PDF without a stored template), form-field listing,
  shared models, skins, embed-editor sessions and optional usage reporting.
