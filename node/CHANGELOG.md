# Changelog — @renderapi/client (Node.js)

## 1.0.0

- First release: render text / HTML, PDF and decision templates (`renderText`, `renderPdf`, `evaluate`,
  or `render` for any type), with `draft`, `version`, `strict` and `watermark` options and the variant
  that rendered (`…WithVariant`). Combined PDFs, express PDFs (no stored template) and PDF form fields.
  Template, skin, shared model and filter list management, usage (`getUsage`, `getTemplateUsage`), embed
  sessions and `verifyWebhookSignature`. Retries rate-limited requests. TypeScript types included; no
  runtime dependencies; Node 18+. `getTemplateSchema` returns a template's data as JSON Schema.
  `createWordTemplate` / `replaceTemplateWord` for PDF templates designed in Word, and `images` items
  (and attachments) in `renderCombinedPdf` make pictures into pages.
