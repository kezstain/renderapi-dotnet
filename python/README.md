# renderapi-client

The official Python client for [Render API](https://renderapi.com): render PDF, text / HTML email and
true / false decision templates from JSON, and manage templates, skins and filter lists.

```bash
pip install renderapi-client
```

Python 3.9 or later; one dependency, [httpx](https://www.python-httpx.org/). Every render happens on
Render API's servers and counts towards your plan.

## Rendering

```python
from renderapi_client import RenderApi

with RenderApi() as api:                       # api_key from RENDERAPI_KEY, or RenderApi("your key")
    html = api.render_text("TEMPLATE_ID", {"Customer": {"Name": "Jane"}})

    pdf = api.render_pdf("INVOICE_ID", order, watermark={"text": "COPY"})
    open("invoice.pdf", "wb").write(pdf)

    decision = api.evaluate("RULE_ID", {"Spend": 900})
    print(decision.result, decision.matched_rule)
```

Options for every render: `draft=True` (the unpublished draft), `version=` (a published version id from
`list_template_versions`), `watermark=` (PDFs) and **`strict=True`**: the server checks the data against
the template's JSON model and refuses it — a `RenderApiError` whose `errors` name each missing or
misshapen field — instead of rendering those fields empty. Use it whenever a program or an AI model
writes the data. `get_template_schema(id)` gives the same rules as a JSON Schema, e.g. for the model's
structured output.

asyncio: `AsyncRenderApi` has the same methods — `async with AsyncRenderApi() as api: await api.render_text(...)`.

### Which variant rendered

```python
out = api.render_text_with_variant("TEMPLATE_ID", data)
out.value, out.variant.alternative, out.variant.is_default, out.variant.version
```

Log it with your analytics to know which alternative (A/B variant or audience) someone saw;
`get_template_usage(template_id=...)` reports each alternative's share of renders.

### Several PDFs in one

```python
result = api.render_combined_pdf([
    {"pdf": "cover.pdf"},                                   # a ready-made PDF, as it is (free)
    {"template_id": "INVOICE_ID"},
    {"template_id": "SLIP_ID", "data": {"Copy": "Warehouse"},
     "attachments": [{"pdf": terms_bytes, "position": "after"}]},
], data=order)                                              # shared by every template item
open("pack.pdf", "wb").write(result.pdf)
```

A PDF can be bytes, a path or an open binary file. Without a stored template:
`render_express_pdf(pdf, model)` fills a PDF's form fields (or `mappings=` place values at coordinates),
`render_express_combined_pdf` does several, and `list_pdf_form_fields(pdf)` lists the field names to use
as JSON keys.

## Managing templates

With an API key that has template management (keys as in the [API reference](https://renderapi.com/swagger)):

```python
template = api.create_template({
    "name": "Welcome email",
    "type": "text",
    "content": "<p>Hi {{Customer.Name}}</p>",
    "jsonModel": {"Customer": {"Name": "Jane"}},
    "splitBy": ".Customer.Id",
    "alternatives": [{"name": "Short", "share": 50, "content": "<p>Hey {{Customer.Name}}!</p>"}],
    "publish": True,
})
```

`"type": "pdf", "source": "html"` creates a PDF designed in HTML (with `pageSetup`); `create_pdf_template(name, pdf)`
one from your own PDF. Also: `list_templates`, `get_template`, `update_template`, `publish_template`,
`unpublish_template`, `lock_template`, `delete_template`, the layout calls for uploaded PDFs, skins
(`list_skins`, `create_skin`, …), shared models and filter lists (`change_filter_list_items(id, add=[...], remove=[...])`).
Management calls return the API's JSON as dicts.

## Errors and retries

Failed calls raise `RenderApiError` with `status`, a readable message, `title`, `errors` (one per
field) and `retry_after`. Requests refused by the rate limiter (429) are retried after `Retry-After`,
up to `max_retries` (default 2); the monthly render limit isn't.

```python
RenderApi(api_key, base_url="https://renderapi.com", timeout=60.0, max_retries=2)
```

## Webhooks

```python
from renderapi_client import verify_webhook_signature

# Flask
if not verify_webhook_signature(request.get_data(), request.headers.get("X-Webhook-Signature"), secret):
    abort(401)
```

Pass the raw body, before JSON parsing.

## Links

- [Node.js and Python guide](https://renderapi.com/guides/node-python-clients)
- [API reference](https://renderapi.com/swagger)

## Development

```bash
pip install -e ".[test]"
pytest
```

MIT licence.
