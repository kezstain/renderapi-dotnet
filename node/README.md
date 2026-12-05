# @renderapi/client

The official Node.js client for [Render API](https://renderapi.com): render PDF, text / HTML email and
true / false decision templates from JSON, and manage templates, skins and filter lists.

```bash
npm install @renderapi/client
```

Node 18 or later. TypeScript types included; no runtime dependencies. Every render happens on Render
API's servers and counts towards your plan.

## Rendering

```ts
import { RenderApi } from '@renderapi/client';
import { writeFile } from 'node:fs/promises';

const api = new RenderApi({ apiKey: process.env.RENDERAPI_KEY });   // or just new RenderApi()

const html = await api.renderText('TEMPLATE_ID', { Customer: { Name: 'Jane' } });
const pdf = await api.renderPdf('INVOICE_ID', order, { watermark: { text: 'COPY' } });
await writeFile('invoice.pdf', pdf);

const { result, matchedRule } = await api.evaluate('RULE_ID', { Spend: 900 });
```

Options for every render: `draft` (the unpublished draft), `version` (a published version id from
`listTemplateVersions`), `watermark` (PDFs) and **`strict`**: the server checks the data against the
template's JSON model and refuses it — a `RenderApiError` whose `errors` name each missing or misshapen
field — instead of rendering those fields empty. Use it whenever a program or an AI model writes the data.
`getTemplateSchema(id)` gives the same rules as a JSON Schema, e.g. for the model's structured output.

### Which variant rendered

```ts
const { value, variant } = await api.renderTextWithVariant('TEMPLATE_ID', data);
// variant: { alternative: 'Plan B', isDefault: false, version: '12' }
```

Log it with your analytics to know which alternative (A/B variant or audience) someone saw;
`getTemplateUsage({ templateId })` reports each alternative's share of renders.

### Several PDFs in one

```ts
const { pdf } = await api.renderCombinedPdf({
  data: order,                                  // shared by every template item
  items: [
    { pdf: coverPdf },                          // a ready-made PDF, as it is (free)
    { templateId: 'INVOICE_ID' },
    { templateId: 'SLIP_ID', data: { Copy: 'Warehouse' }, attachments: [{ pdf: termsPdf, position: 'after' }] },
  ],
});
```

Without a stored template: `renderExpressPdf({ pdf, model })` fills a PDF's form fields (or `mappings`
place values at coordinates), `renderExpressCombinedPdf` does several, and `listPdfFormFields(pdf)` lists
the field names to use as JSON keys.

## Managing templates

With an API key that has template management:

```ts
const template = await api.createTemplate({
  name: 'Welcome email',
  type: 'text',
  content: '<p>Hi {{Customer.Name}}</p>',
  jsonModel: { Customer: { Name: 'Jane' } },
  splitBy: '.Customer.Id',
  alternatives: [{ name: 'Short', share: 50, content: '<p>Hey {{Customer.Name}}!</p>' }],
  publish: true,
});
```

`type: 'pdf', source: 'html'` creates a PDF designed in HTML (with `pageSetup`); `createPdfTemplate({ name, pdf })`
one from your own PDF. Also: `listTemplates`, `getTemplate`, `updateTemplate`, `publishTemplate`,
`unpublishTemplate`, `lockTemplate`, `deleteTemplate`, the layout calls for uploaded PDFs, skins
(`listSkins`, `createSkin`, …), shared models and filter lists (`changeFilterListItems(id, { add, remove })`).

## Errors and retries

Failed calls throw `RenderApiError` with `status`, a readable `message`, `title`, `errors` (one per field)
and `retryAfter`. Requests refused by the rate limiter (429) are retried after `Retry-After`, up to
`maxRetries` (default 2); the monthly render limit isn't.

```ts
new RenderApi({ apiKey, baseUrl: 'https://renderapi.com', timeoutMs: 60_000, maxRetries: 2 });
```

## Webhooks

```ts
import { verifyWebhookSignature } from '@renderapi/client';

// Express: app.post('/hooks/renderapi', express.raw({ type: 'application/json' }), …)
if (!verifyWebhookSignature(req.body, req.get('X-Webhook-Signature'), process.env.RENDERAPI_WEBHOOK_SECRET!))
  return res.sendStatus(401);
```

Pass the raw body, before JSON parsing.

## Links

- [Node.js and Python guide](https://renderapi.com/guides/node-python-clients)
- [API reference](https://renderapi.com/swagger)

## Development

```bash
npm install
npm test      # Node 23.6+ (runs the TypeScript tests directly); the package itself supports Node 18+
npm run build
```

MIT licence.
