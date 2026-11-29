# Changelog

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
