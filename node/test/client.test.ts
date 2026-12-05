// No network or API key needed: every test answers from a fake fetch.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { createHmac } from 'node:crypto';
import { RenderApi, RenderApiError, verifyWebhookSignature } from '../src/index.ts';

interface Call { url: URL; method: string; headers: Record<string, string>; body: unknown }

function fake(...responses: Array<Response | (() => Response)>) {
  const calls: Call[] = [];
  const fetchImpl = (async (input: URL, init: RequestInit) => {
    calls.push({ url: new URL(input), method: init.method!, headers: init.headers as Record<string, string>, body: init.body });
    const next = responses.shift();
    if (!next) throw new Error('No more fake responses');
    return typeof next === 'function' ? next() : next;
  }) as unknown as typeof fetch;
  const client = new RenderApi({ apiKey: 'test-key', baseUrl: 'https://api.example/', fetch: fetchImpl });
  return { client, calls };
}

const json = (value: unknown, init: ResponseInit = {}) =>
  new Response(JSON.stringify(value), { ...init, headers: { 'content-type': 'application/json', ...(init.headers as Record<string, string>) } });

test('renders text with the key, the options as query and the data as body', async () => {
  const { client, calls } = fake(new Response('Hello Jane', {
    headers: { 'content-type': 'text/plain', 'x-renderapi-alternative': 'Gold%20customers', 'x-renderapi-alternative-default': 'false', 'x-renderapi-version': '12' },
  }));
  const out = await client.renderTextWithVariant('abc', { Name: 'Jane' }, { version: 12, strict: true });

  assert.equal(out.value, 'Hello Jane');
  assert.deepEqual(out.variant, { alternative: 'Gold customers', isDefault: false, version: '12' });
  assert.equal(calls[0].method, 'POST');
  assert.equal(calls[0].url.href, 'https://api.example/api/templates/abc/render?version=12&strict=true');
  assert.equal(calls[0].headers['X-Api-Key'], 'test-key');
  assert.equal(calls[0].headers['Content-Type'], 'application/json');
  assert.equal(calls[0].body, '{"Name":"Jane"}');
});

test('renders a PDF with a watermark and returns its bytes', async () => {
  const { client, calls } = fake(new Response(new Uint8Array([37, 80, 68, 70]), { headers: { 'content-type': 'application/pdf' } }));
  const pdf = await client.renderPdf('inv', {}, { draft: true, watermark: { text: 'DRAFT', color: '#CC0000', opacity: 0.3 } });

  assert.deepEqual([...pdf], [37, 80, 68, 70]);
  const q = calls[0].url.searchParams;
  assert.equal(q.get('draft'), 'true');
  assert.equal(q.get('watermark'), 'DRAFT');
  assert.equal(q.get('watermarkColor'), '#CC0000');
  assert.equal(q.get('watermarkOpacity'), '0.3');
});

test('evaluates a decision template', async () => {
  const { client } = fake(json({ result: true, matchedRule: 'VIP' }));
  assert.deepEqual(await client.evaluate('rule', { Spend: 900 }), { result: true, matchedRule: 'VIP' });
});

test('says which method to use when the template is another type', async () => {
  const { client } = fake(new Response('text', { headers: { 'content-type': 'text/html' } }));
  await assert.rejects(client.renderPdf('abc'), /rendered text, not pdf: use renderText/);
});

test('a strict render that is refused names each field', async () => {
  const { client } = fake(json({ message: "The data doesn't fit the template's JSON model (strict=true); nothing was rendered.", errors: ['Customer.Email: missing.'] }, { status: 400 }));
  const error = await client.renderText('abc', {}, { strict: true }).catch((e) => e);

  assert.ok(error instanceof RenderApiError);
  assert.equal(error.status, 400);
  assert.deepEqual(error.errors, ['Customer.Email: missing.']);
  assert.match(error.message, /nothing was rendered[\s\S]*Customer\.Email: missing\./);
});

test('problem details: title, detail and validation errors by field', async () => {
  const { client } = fake(json({ title: 'One or more validation errors occurred.', errors: { Name: ['The Name field is required.'] } }, { status: 400 }));
  const error = await client.createTemplate({ name: '', type: 'text' }).catch((e) => e);

  assert.equal(error.title, 'One or more validation errors occurred.');
  assert.deepEqual(error.errors, ['Name: The Name field is required.']);
});

test('retries a rate-limited request after Retry-After', async () => {
  const { client, calls } = fake(
    json({ title: 'Too many requests' }, { status: 429, headers: { 'retry-after': '0.01' } }),
    new Response('ok', { headers: { 'content-type': 'text/plain' } }));
  assert.equal(await client.renderText('abc'), 'ok');
  assert.equal(calls.length, 2);
});

test("doesn't retry the monthly render limit", async () => {
  const { client, calls } = fake(json({ title: 'Monthly render limit reached', detail: 'Resets on 1 January.' }, { status: 429, headers: { 'retry-after': '1' } }));
  const error = await client.renderText('abc').catch((e) => e);

  assert.equal(calls.length, 1);
  assert.equal(error.status, 429);
  assert.equal(error.retryAfter, 1);
  assert.match(error.message, /Resets on 1 January/);
});

test('combined PDFs send ready-made PDFs as base64 and read each item’s variant', async () => {
  const { client, calls } = fake(new Response(new Uint8Array([1]), {
    headers: { 'content-type': 'application/pdf', 'x-renderapi-alternatives': 'Default,Plan%20B', 'x-renderapi-versions': '4,draft' },
  }));
  const result = await client.renderCombinedPdf({
    data: { Order: 1 },
    items: [
      { pdf: new Uint8Array([65, 66]), pages: '1' },
      { templateId: 'inv', attachments: [{ pdf: new Uint8Array([67]), afterPage: 1 }] },
    ],
  });

  assert.deepEqual(result.alternatives, ['Default', 'Plan B']);
  assert.deepEqual(result.versions, ['4', 'draft']);
  assert.deepEqual(JSON.parse(calls[0].body as string), {
    data: { Order: 1 },
    items: [
      { pdf: 'QUI=', pages: '1' },
      { templateId: 'inv', attachments: [{ pdf: 'Qw==', afterPage: 1 }] },
    ],
  });
});

test('express renders post the PDF, model and mappings as a form', async () => {
  const { client, calls } = fake(new Response(new Uint8Array([1]), { headers: { 'content-type': 'application/pdf' } }));
  await client.renderExpressPdf({ pdf: new Uint8Array([1, 2]), model: { Name: 'Jane' }, mappings: [{ jsonPropertyPath: 'Name', x: 10, y: 20 }], watermark: { text: 'COPY' } });

  const form = calls[0].body as FormData;
  assert.equal(calls[0].url.pathname, '/api/render/express');
  assert.equal(form.get('model'), '{"Name":"Jane"}');
  assert.equal(form.get('mappings'), '[{"jsonPropertyPath":"Name","x":10,"y":20}]');
  assert.equal(form.get('watermark'), 'COPY');
  assert.equal((form.get('pdf') as Blob).size, 2);
  assert.equal(calls[0].headers['Content-Type'], undefined, 'fetch sets the multipart boundary');
});

test('combined express renders send parallel arrays, empty where an item has none', async () => {
  const { client, calls } = fake(new Response(new Uint8Array([1]), { headers: { 'content-type': 'application/pdf' } }));
  await client.renderExpressCombinedPdf({ items: [{ pdf: new Uint8Array([1]), model: { A: 1 } }, { pdf: new Uint8Array([2]), pages: '2-' }] });

  const form = calls[0].body as FormData;
  assert.equal(form.getAll('pdfs').length, 2);
  assert.deepEqual(form.getAll('models'), ['{"A":1}', '']);
  assert.deepEqual(form.getAll('pages'), ['', '2-']);
  assert.deepEqual(form.getAll('mappings'), []);
});

test('template usage asks for the range as dates', async () => {
  const report = { from: '2026-11-01', to: '2026-11-30', templates: [{ id: 'abc', name: 'Welcome', outputType: 'Text', renders: 40, alternatives: [{ name: 'B', renders: 19, api: 19, client: 0, percent: 47.5 }] }] };
  const { client, calls } = fake(json(report));
  const result = await client.getTemplateUsage({ templateId: 'abc', from: new Date(Date.UTC(2026, 10, 1)), to: '2026-11-30' });

  assert.equal(calls[0].url.search, '?templateId=abc&from=2026-11-01&to=2026-11-30');
  assert.equal(result.templates[0].alternatives[0].percent, 47.5);
});

test('management calls use the documented routes', async () => {
  const { client, calls } = fake(json([]), json({}), json({}), new Response(null, { status: 204 }), json({}), json({}));
  await client.listTemplates({ status: 'draft' });
  await client.changeFilterListItems('fl1', { add: ['x'] });
  await client.unpublishSkin('s1', { force: true });
  await client.deleteTemplate('t 1');
  await client.setTemplateLayout('t1', { fields: [] }, { alternative: 3 });
  await client.assignTemplateSkin('t1', { skinId: 's1', allAlternatives: true });

  assert.deepEqual(calls.map((c) => `${c.method} ${c.url.pathname}${c.url.search}`), [
    'GET /api/templates?status=draft',
    'POST /api/filterlists/fl1/items',
    'POST /api/skins/s1/unpublish?force=true',
    'DELETE /api/templates/t%201',
    'PUT /api/templates/t1/layout?alternative=3',
    'PUT /api/templates/t1/skin',
  ]);
});

test('needs an API key', () => {
  const saved = process.env.RENDERAPI_KEY;
  delete process.env.RENDERAPI_KEY;
  try { assert.throws(() => new RenderApi(), /API key/); } finally { if (saved !== undefined) process.env.RENDERAPI_KEY = saved; }
});

test('verifies webhook signatures', () => {
  const body = '{"event":"template.published"}';
  const signature = 'sha256=' + createHmac('sha256', 'whsec').update(body).digest('hex');

  assert.equal(verifyWebhookSignature(body, signature, 'whsec'), true);
  assert.equal(verifyWebhookSignature(new TextEncoder().encode(body), signature.toUpperCase().replace('SHA256=', 'sha256='), 'whsec'), true);
  assert.equal(verifyWebhookSignature(body + ' ', signature, 'whsec'), false);
  assert.equal(verifyWebhookSignature(body, 'sha256=00', 'whsec'), false);
  assert.equal(verifyWebhookSignature(body, null, 'whsec'), false);
});

test('asks for a template’s schema', async () => {
  const { client, calls } = fake(json({ type: 'object', required: ['Name'] }));
  const schema = await client.getTemplateSchema('abc', { draft: true });
  assert.deepEqual(schema.required, ['Name']);
  assert.equal(`${calls[0].method} ${calls[0].url.pathname}${calls[0].url.search}`, 'GET /api/templates/abc/schema?draft=true');
});

test('word templates upload the .docx', async () => {
  const { client, calls } = fake(json({ id: 'w1', pdfSource: 'word' }), json({ id: 'w1' }));
  await client.createWordTemplate({ name: 'Invoice', docx: new Uint8Array([80, 75, 3, 4]) });
  await client.replaceTemplateWord('w1', new Uint8Array([80, 75, 3, 4]), { alternative: 2 });

  const form = calls[0].body as FormData;
  assert.equal(calls[0].url.pathname, '/api/templates/word');
  assert.equal(form.get('name'), 'Invoice');
  assert.equal((form.get('docx') as Blob).type, 'application/vnd.openxmlformats-officedocument.wordprocessingml.document');
  assert.equal(form.get('jsonModel'), null);
  assert.equal(`${calls[1].method} ${calls[1].url.pathname}${calls[1].url.search}`, 'PUT /api/templates/w1/word?alternative=2');
});

test('combined PDFs send pictures as base64', async () => {
  const { client, calls } = fake(new Response(new Uint8Array([1]), { headers: { 'content-type': 'application/pdf' } }));
  await client.renderCombinedPdf({
    items: [
      { images: [new Uint8Array([137, 80, 78, 71]), 'data:image/png;base64,AAAA'], imageLayout: { paper: 'A4', margin: 5 } },
      { templateId: 'inv', attachments: [{ images: [new Uint8Array([255, 216, 255])], afterPage: 1 }] },
    ],
  });
  assert.deepEqual(JSON.parse(calls[0].body as string).items, [
    { images: ['iVBORw==', 'data:image/png;base64,AAAA'], imageLayout: { paper: 'A4', margin: 5 } },
    { templateId: 'inv', attachments: [{ images: ['/9j/'], afterPage: 1 }] },
  ]);
});
