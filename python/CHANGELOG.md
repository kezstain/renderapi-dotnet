# Changelog — renderapi-client (Python)

## 1.0.0

- First release: render text / HTML, PDF and decision templates (`render_text`, `render_pdf`, `evaluate`,
  or `render` for any type), with `draft`, `version`, `strict` and `watermark` options and the variant
  that rendered (`…_with_variant`). Combined PDFs, express PDFs (no stored template) and PDF form fields.
  Template, skin, shared model and filter list management, usage (`get_usage`, `get_template_usage`),
  embed sessions and `verify_webhook_signature`. Sync (`RenderApi`) and asyncio (`AsyncRenderApi`)
  clients on httpx; retries rate-limited requests. Python 3.9+. `get_template_schema` returns a
  template's data as JSON Schema. `create_word_template` / `replace_template_word` for PDF templates
  designed in Word, and `images` items (and attachments) in `render_combined_pdf` make pictures into pages.
