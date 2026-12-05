/**
 * The official Node.js client for Render API (https://renderapi.com): render PDF, text / HTML email and
 * true / false decision templates from JSON, and manage templates, skins and filter lists.
 *
 * Everything renders on Render API's servers (the .NET client can also render text locally). No runtime
 * dependencies: it uses the fetch, FormData and Blob built into Node 18+.
 */
import { createHmac, timingSafeEqual } from 'node:crypto';

export const VERSION = '1.0.0';
const DEFAULT_BASE_URL = 'https://renderapi.com';

// ── Types ─────────────────────────────────────────────────────────────────────

/** JSON data for a render: an object shaped like the template's JSON model. */
export type JsonObject = { [key: string]: unknown };

/** A PDF's bytes. */
export type PdfInput = Uint8Array | ArrayBuffer | Blob;

export interface ClientOptions {
  /** Your API key (portal → API Keys). Default: the RENDERAPI_KEY environment variable. */
  apiKey?: string;
  /** Default: https://renderapi.com (or RENDERAPI_BASE_URL). */
  baseUrl?: string;
  /** Per request, in milliseconds. Default 60000 (combined PDFs can take a while). */
  timeoutMs?: number;
  /**
   * Retries of a request the rate limiter refused (429, after its Retry-After), and of reads that met a
   * gateway error (502 / 503 / 504). The monthly render limit isn't retried. Default 2.
   */
  maxRetries?: number;
  /** A fetch to use instead of the global one (tests, proxies). */
  fetch?: typeof fetch;
}

/** Which alternative and version a render used (from the X-RenderApi-* response headers). */
export interface RenderVariant {
  /** The alternative's name ("Default" when no filter or share picked another). */
  alternative: string;
  /** True when the default alternative rendered. */
  isDefault: boolean;
  /** The published version id rendered, or "draft". */
  version: string | null;
}

export interface RenderOptions {
  /** Render the draft instead of the published version. */
  draft?: boolean;
  /** Render this published version (from listTemplateVersions) instead of the live one. Not with draft. */
  version?: number;
  /**
   * Refuse data that's missing fields of the template's JSON model (a RenderApiError, status 400, whose
   * `errors` name each field) instead of rendering them empty. Recommended when a model writes the data.
   */
  strict?: boolean;
  /** PDFs: a diagonal text watermark on every page (free). */
  watermark?: Watermark;
  signal?: AbortSignal;
}

export interface Watermark {
  /** 1–50 Latin-1 characters, e.g. "DRAFT". */
  text: string;
  /** "#RRGGBB"; default grey. */
  color?: string;
  /** 0.05–1; default 0.2. */
  opacity?: number;
}

export interface BooleanResult {
  result: boolean;
  /** The first matching rule's name, or null. */
  matchedRule: string | null;
}

/** A render's output, whatever the template's type. */
export interface RenderOutput {
  type: 'text' | 'pdf' | 'boolean';
  /** Text templates: the merged text or HTML. */
  text?: string;
  /** PDF templates: the file. */
  pdf?: Uint8Array;
  /** Boolean templates: the decision. */
  decision?: BooleanResult;
  /** Null only if the server didn't say. */
  variant: RenderVariant | null;
}

export interface Rendered<T> {
  value: T;
  variant: RenderVariant | null;
}

export interface CombinedTemplateItem {
  templateId: string;
  data?: JsonObject;
  draft?: boolean;
  version?: number;
  /** "1-3,5"; "4-" means to the end. */
  pages?: string;
  watermark?: Watermark;
  /** Ready-made PDFs, or pictures (`images`), placed before, after or inside the rendered template. */
  attachments?: Array<({ pdf: PdfInput } | { images: ImageInput[]; imageLayout?: ImageLayout }) & { pages?: string; position?: 'before' | 'after'; afterPage?: number }>;
}

export interface CombinedPdfItem {
  /** A ready-made PDF, included as it is (free). */
  pdf: PdfInput;
  pages?: string;
}

/** A PNG or JPEG: bytes, or a base64 string / `data:image/png;base64,…` URI. */
export type ImageInput = Uint8Array | ArrayBuffer | Blob | string;

/** How pictures become pages. Default: each page is the picture's own size. */
export interface ImageLayout {
  /** "fit" (default) or a paper size; on paper the picture is scaled down to fit and centred. */
  paper?: 'fit' | 'A4' | 'Letter' | 'Legal' | 'A3' | 'A5';
  /** On paper; unset follows each picture's shape. */
  landscape?: boolean;
  /** mm around each picture (0–50); default 10 on paper, 0 for "fit". */
  margin?: number;
}

export interface CombinedImagesItem {
  /** Pictures made into pages, one each. A request of only pictures counts as one render. */
  images: ImageInput[];
  imageLayout?: ImageLayout;
  pages?: string;
  watermark?: Watermark;
}

export interface CombinedRenderRequest {
  items: Array<CombinedTemplateItem | CombinedPdfItem | CombinedImagesItem>;
  /** Shared by every template item; an item's own data overrides its fields. */
  data?: JsonObject;
  watermark?: Watermark;
}

export interface CombinedRenderResult {
  pdf: Uint8Array;
  /** One per template item, in order: the alternative each used. */
  alternatives: string[];
  /** One per template item: the version id each used, or "draft". */
  versions: string[];
}

/** Where a value goes on a PDF without a stored template (express renders). Points from the top-left. */
export interface FieldMapping {
  fieldName?: string;
  jsonPropertyPath: string;
  page?: number;
  x?: number;
  y?: number;
  width?: number;
  height?: number;
  fontSize?: number;
  alignment?: 'Left' | 'Center' | 'Right';
}

export interface ExpressItem {
  pdf: PdfInput;
  /** Omit (or {}) to include the PDF as it is. */
  model?: JsonObject;
  mappings?: FieldMapping[];
  pages?: string;
}

export interface PdfFormField {
  name: string;
  type: string;
  page: number;
}

export interface TemplateSummary {
  id: string;
  name: string;
  outputType: 'Text' | 'Pdf' | 'Boolean';
  isPublished: boolean;
  hasDraftChanges: boolean;
  isLocked: boolean;
  publishedAt: string | null;
  createdAt: string;
  updatedAt: string;
  [key: string]: unknown;
}

export interface TemplateDetail extends TemplateSummary {
  publishedVersionId: number | null;
  jsonModel?: unknown;
  splitBy?: string | null;
  pdfSource?: 'upload' | 'html';
  pageSetup?: PageSetup | null;
  alternatives: Array<{ id: number; name: string; filter: string | null; share?: number | null; sortOrder: number; isDefault: boolean; isPublished: boolean; skinId?: string | null }>;
}

export interface TemplateVersion {
  id: number;
  publishedAt: string;
  publishedBy: string | null;
  isLive: boolean;
}

export interface PageSetup {
  paper?: 'A4' | 'Letter' | 'Legal' | 'A3' | 'A5';
  landscape?: boolean;
  marginTop?: number;
  marginRight?: number;
  marginBottom?: number;
  marginLeft?: number;
  /** Plain text across the top of every page: {{Field}}, {page}, {pages}. */
  header?: string | null;
  footer?: string | null;
}

export interface AlternativeRequest {
  name: string;
  /** Targeting, e.g. ".Customer.Tier = 'Gold'". */
  filter?: string;
  /** An A/B share, 1–100 (instead of a filter); needs splitBy. */
  share?: number;
  content?: string;
  skinId?: string;
}

export interface CreateTemplateRequest {
  name: string;
  /** "text", "boolean", or "pdf" with source "html". */
  type: 'text' | 'boolean' | 'pdf';
  source?: 'html';
  content?: string;
  jsonModel?: unknown;
  skinId?: string;
  /** The field an A/B split is sticky by, e.g. ".CustomerId". */
  splitBy?: string;
  alternatives?: AlternativeRequest[];
  /** Boolean templates. */
  rules?: Array<{ name: string; filter?: string; share?: number }>;
  pageSetup?: PageSetup;
  publish?: boolean;
}

export type UpdateTemplateRequest = Partial<Omit<CreateTemplateRequest, 'type' | 'source' | 'publish'>>;

export interface FilterList {
  id: string;
  name: string;
  items: string[];
  updatedAt: string;
}

export interface UsageSummary {
  plan: string;
  periodStart: string;
  periodEnd: string;
  rendersIncluded: number | null;
  rendersUsed: number;
  overageRenders: number;
  hardLimit: boolean;
  storageUsedBytes: number;
  storageIncludedBytes: number | null;
}

export interface TemplateUsageReport {
  from: string;
  to: string;
  templates: Array<{
    id: string;
    name: string;
    outputType: string;
    renders: number;
    alternatives: Array<{ name: string; renders: number; api: number; client: number; percent: number }>;
  }>;
}

// ── Errors ────────────────────────────────────────────────────────────────────

/** The API answered with an error. `message` is written to be shown; `errors` name the fields at fault. */
export class RenderApiError extends Error {
  readonly status: number;
  /** The problem title (e.g. "Monthly render limit reached", "Plan limit"), if any. */
  readonly title: string | null;
  /** One message per problem, each naming the field (validation and strict renders). */
  readonly errors: string[];
  /** e.g. "locked" (423). */
  readonly code: string | null;
  /** Seconds to wait, from Retry-After (429). */
  readonly retryAfter: number | null;
  /** The parsed JSON body, or the raw text. */
  readonly body: unknown;

  constructor(status: number, message: string, details: { title?: string | null; errors?: string[]; code?: string | null; retryAfter?: number | null; body?: unknown } = {}) {
    super(message);
    this.name = 'RenderApiError';
    this.status = status;
    this.title = details.title ?? null;
    this.errors = details.errors ?? [];
    this.code = details.code ?? null;
    this.retryAfter = details.retryAfter ?? null;
    this.body = details.body;
  }
}

// ── Client ────────────────────────────────────────────────────────────────────

type Query = Record<string, string | number | boolean | undefined | null>;

interface RequestOptions {
  query?: Query;
  json?: unknown;
  form?: FormData;
  signal?: AbortSignal;
}

export class RenderApi {
  private readonly apiKey: string;
  private readonly baseUrl: string;
  private readonly timeoutMs: number;
  private readonly maxRetries: number;
  private readonly fetchImpl: typeof fetch;

  constructor(options: ClientOptions = {}) {
    const env = typeof process !== 'undefined' ? process.env : {};
    const apiKey = options.apiKey ?? env.RENDERAPI_KEY;
    if (!apiKey) throw new Error('An API key is needed: pass { apiKey } or set RENDERAPI_KEY.');
    this.apiKey = apiKey;
    this.baseUrl = (options.baseUrl ?? env.RENDERAPI_BASE_URL ?? DEFAULT_BASE_URL).replace(/\/+$/, '');
    this.timeoutMs = options.timeoutMs ?? 60_000;
    this.maxRetries = options.maxRetries ?? 2;
    this.fetchImpl = options.fetch ?? globalThis.fetch;
    if (!this.fetchImpl) throw new Error('No fetch available: use Node 18 or later, or pass { fetch }.');
  }

  // ── Rendering ───────────────────────────────────────────────────────────────

  /** Render any template; the output's `type` says which of `text`, `pdf` or `decision` is set. */
  async render(templateId: string, data: JsonObject = {}, options: RenderOptions = {}): Promise<RenderOutput> {
    const response = await this.send('POST', `/api/templates/${enc(templateId)}/render`, {
      query: {
        draft: options.draft || undefined,
        version: options.version,
        strict: options.strict || undefined,
        watermark: options.watermark?.text,
        watermarkColor: options.watermark?.color,
        watermarkOpacity: options.watermark?.opacity,
      },
      json: data,
      signal: options.signal,
    });
    const variant = variantOf(response.headers);
    const type = response.headers.get('content-type') ?? '';
    if (type.startsWith('application/pdf')) return { type: 'pdf', pdf: new Uint8Array(await response.arrayBuffer()), variant };
    if (type.startsWith('application/json')) return { type: 'boolean', decision: (await response.json()) as BooleanResult, variant };
    return { type: 'text', text: await response.text(), variant };
  }

  /** Render a text / HTML template. */
  async renderText(templateId: string, data: JsonObject = {}, options: RenderOptions = {}): Promise<string> {
    return (await this.renderTextWithVariant(templateId, data, options)).value;
  }

  async renderTextWithVariant(templateId: string, data: JsonObject = {}, options: RenderOptions = {}): Promise<Rendered<string>> {
    const output = await this.render(templateId, data, options);
    return { value: expect(output, 'text', templateId).text!, variant: output.variant };
  }

  /** Render a PDF template. */
  async renderPdf(templateId: string, data: JsonObject = {}, options: RenderOptions = {}): Promise<Uint8Array> {
    return (await this.renderPdfWithVariant(templateId, data, options)).value;
  }

  async renderPdfWithVariant(templateId: string, data: JsonObject = {}, options: RenderOptions = {}): Promise<Rendered<Uint8Array>> {
    const output = await this.render(templateId, data, options);
    return { value: expect(output, 'pdf', templateId).pdf!, variant: output.variant };
  }

  /** Evaluate a boolean (decision) template. */
  async evaluate(templateId: string, data: JsonObject = {}, options: RenderOptions = {}): Promise<BooleanResult> {
    return (await this.evaluateWithVariant(templateId, data, options)).value;
  }

  async evaluateWithVariant(templateId: string, data: JsonObject = {}, options: RenderOptions = {}): Promise<Rendered<BooleanResult>> {
    const output = await this.render(templateId, data, options);
    return { value: expect(output, 'boolean', templateId).decision!, variant: output.variant };
  }

  /** Render PDF templates, with ready-made PDFs (cover pages, terms) before, after or inside them, into one PDF. */
  async renderCombinedPdf(request: CombinedRenderRequest, options: { signal?: AbortSignal } = {}): Promise<CombinedRenderResult> {
    const items = await Promise.all(request.items.map(async (item) => {
      if ('templateId' in item) {
        const { attachments, ...rest } = item;
        return {
          ...rest,
          attachments: attachments && await Promise.all(attachments.map(async (a) =>
            'images' in a ? { ...a, images: await Promise.all(a.images.map(imageText)) } : { ...a, pdf: await base64(a.pdf) })),
        };
      }
      if ('images' in item) return { ...item, images: await Promise.all(item.images.map(imageText)) };
      return { pdf: await base64(item.pdf), pages: item.pages };
    }));
    const response = await this.send('POST', '/api/templates/render-combined', {
      json: { items, data: request.data, watermark: request.watermark },
      signal: options.signal,
    });
    return {
      pdf: new Uint8Array(await response.arrayBuffer()),
      alternatives: listHeader(response.headers.get('x-renderapi-alternatives')),
      versions: listHeader(response.headers.get('x-renderapi-versions')),
    };
  }

  /** Fill a PDF's form fields from `model` without storing a template. Counts as a render. */
  async renderExpressPdf(request: { pdf: PdfInput; model: JsonObject; mappings?: FieldMapping[]; watermark?: Watermark }, options: { signal?: AbortSignal } = {}): Promise<Uint8Array> {
    const form = new FormData();
    form.append('pdf', blob(request.pdf), 'document.pdf');
    form.append('model', JSON.stringify(request.model));
    if (request.mappings) form.append('mappings', JSON.stringify(request.mappings));
    appendWatermark(form, request.watermark);
    const response = await this.send('POST', '/api/render/express', { form, signal: options.signal });
    return new Uint8Array(await response.arrayBuffer());
  }

  /** Several express PDFs into one. An item without a model is included as it is (free). */
  async renderExpressCombinedPdf(request: { items: ExpressItem[]; watermark?: Watermark }, options: { signal?: AbortSignal } = {}): Promise<Uint8Array> {
    const form = new FormData();
    const withMappings = request.items.some((i) => i.mappings);
    const withPages = request.items.some((i) => i.pages);
    request.items.forEach((item, i) => {
      form.append('pdfs', blob(item.pdf), `document-${i + 1}.pdf`);
      form.append('models', item.model && Object.keys(item.model).length > 0 ? JSON.stringify(item.model) : '');
      if (withMappings) form.append('mappings', item.mappings ? JSON.stringify(item.mappings) : '');
      if (withPages) form.append('pages', item.pages ?? '');
    });
    appendWatermark(form, request.watermark);
    const response = await this.send('POST', '/api/render/express-combined', { form, signal: options.signal });
    return new Uint8Array(await response.arrayBuffer());
  }

  /** A PDF's form fields — the JSON keys an express render fills. Free. */
  async listPdfFormFields(pdf: PdfInput, options: { signal?: AbortSignal } = {}): Promise<PdfFormField[]> {
    const form = new FormData();
    form.append('pdf', blob(pdf), 'document.pdf');
    return this.json<PdfFormField[]>('POST', '/api/render/express-fields', { form, signal: options.signal });
  }

  // ── Templates ───────────────────────────────────────────────────────────────

  listTemplates(options: { status?: 'published' | 'draft' } = {}): Promise<TemplateSummary[]> {
    return this.json('GET', '/api/templates', { query: { status: options.status } });
  }

  getTemplate(templateId: string): Promise<TemplateDetail> {
    return this.json('GET', `/api/templates/${enc(templateId)}`);
  }

  /** Published versions, newest first; render one with `{ version: id }`. */
  listTemplateVersions(templateId: string): Promise<TemplateVersion[]> {
    return this.json('GET', `/api/templates/${enc(templateId)}/versions`);
  }

  /**
   * The template's JSON model as a JSON Schema (draft 2020-12): the data a render expects, every field
   * required — e.g. the structured-output schema for an AI model that writes the data.
   */
  getTemplateSchema(templateId: string, options: { draft?: boolean; version?: number } = {}): Promise<JsonObject> {
    return this.json('GET', `/api/templates/${enc(templateId)}/schema`, { query: { draft: options.draft || undefined, version: options.version } });
  }

  /** Freeze a template: no edits, publishing or deleting until unlocked. Rendering still works. */
  lockTemplate(templateId: string): Promise<JsonObject> {
    return this.json('POST', `/api/templates/${enc(templateId)}/lock`);
  }

  unlockTemplate(templateId: string): Promise<JsonObject> {
    return this.json('POST', `/api/templates/${enc(templateId)}/unlock`);
  }

  /** Text, boolean, or PDF designed in HTML (`type: 'pdf', source: 'html'`). Needs template management. */
  createTemplate(request: CreateTemplateRequest): Promise<TemplateDetail> {
    return this.json('POST', '/api/templates', { json: request });
  }

  /** A PDF template from your own PDF; returns its layout view (pages, form fields). Needs template management. */
  async createPdfTemplate(request: { name: string; pdf: PdfInput; jsonModel?: unknown; layout?: unknown; publish?: boolean }): Promise<JsonObject> {
    const form = new FormData();
    form.append('name', request.name);
    form.append('pdf', blob(request.pdf), 'template.pdf');
    if (request.jsonModel !== undefined) form.append('jsonModel', JSON.stringify(request.jsonModel));
    if (request.layout !== undefined) form.append('layout', JSON.stringify(request.layout));
    if (request.publish) form.append('publish', 'true');
    return this.json('POST', '/api/templates/pdf', { form });
  }

  /**
   * A PDF template designed in Word: a .docx with merge fields. Without `jsonModel`, one is built from the
   * fields. Renders fill the fields and return a PDF. Needs template management.
   */
  async createWordTemplate(request: { name: string; docx: PdfInput; jsonModel?: unknown; publish?: boolean }): Promise<TemplateDetail> {
    const form = new FormData();
    form.append('name', request.name);
    form.append('docx', docxBlob(request.docx), 'template.docx');
    if (request.jsonModel !== undefined) form.append('jsonModel', JSON.stringify(request.jsonModel));
    if (request.publish) form.append('publish', 'true');
    return this.json('POST', '/api/templates/word', { form });
  }

  /** Replace a Word template's draft .docx. */
  async replaceTemplateWord(templateId: string, docx: PdfInput, options: { alternative?: number } = {}): Promise<TemplateDetail> {
    const form = new FormData();
    form.append('docx', docxBlob(docx), 'template.docx');
    return this.json('PUT', `/api/templates/${enc(templateId)}/word`, { form, query: { alternative: options.alternative } });
  }

  /** Change the draft; every property is optional. */
  updateTemplate(templateId: string, request: UpdateTemplateRequest): Promise<TemplateDetail> {
    return this.json('PUT', `/api/templates/${enc(templateId)}`, { json: request });
  }

  /** An uploaded-PDF template's layout view: pages, form fields and layout. */
  getTemplateLayout(templateId: string, options: { alternative?: number; version?: number } = {}): Promise<JsonObject> {
    return this.json('GET', `/api/templates/${enc(templateId)}/layout`, { query: { alternative: options.alternative, version: options.version } });
  }

  /** Replace an uploaded-PDF template's layout (fields, boxes, sections). */
  setTemplateLayout(templateId: string, layout: unknown, options: { alternative?: number } = {}): Promise<JsonObject> {
    return this.json('PUT', `/api/templates/${enc(templateId)}/layout`, { json: layout, query: { alternative: options.alternative } });
  }

  /** Replace an uploaded-PDF template's file (its layout is kept). */
  async replaceTemplatePdf(templateId: string, pdf: PdfInput, options: { alternative?: number } = {}): Promise<JsonObject> {
    const form = new FormData();
    form.append('pdf', blob(pdf), 'template.pdf');
    return this.json('PUT', `/api/templates/${enc(templateId)}/pdf`, { form, query: { alternative: options.alternative } });
  }

  /** Set (or with skinId "" remove) a text template's skin. */
  assignTemplateSkin(templateId: string, request: { skinId: string; alternativeId?: number; allAlternatives?: boolean }): Promise<JsonObject> {
    return this.json('PUT', `/api/templates/${enc(templateId)}/skin`, { json: request });
  }

  publishTemplate(templateId: string): Promise<JsonObject> {
    return this.json('POST', `/api/templates/${enc(templateId)}/publish`);
  }

  unpublishTemplate(templateId: string): Promise<JsonObject> {
    return this.json('POST', `/api/templates/${enc(templateId)}/unpublish`);
  }

  /** To the recycle bin (restorable in the portal for 7 days). */
  async deleteTemplate(templateId: string): Promise<void> {
    await this.send('DELETE', `/api/templates/${enc(templateId)}`);
  }

  // ── Shared models and filter lists ──────────────────────────────────────────

  listModels(): Promise<JsonObject[]> {
    return this.json('GET', '/api/models');
  }

  /** A shared model: `json` is sample data, `examples` named test cases. */
  getModel(modelId: string): Promise<JsonObject> {
    return this.json('GET', `/api/models/${enc(modelId)}`);
  }

  listFilterLists(): Promise<FilterList[]> {
    return this.json('GET', '/api/filterlists');
  }

  getFilterList(listId: string): Promise<FilterList> {
    return this.json('GET', `/api/filterlists/${enc(listId)}`);
  }

  /** Needs template management. Lists aren't versioned: changes are live on the next render. */
  createFilterList(request: { name: string; items: string[] }): Promise<FilterList> {
    return this.json('POST', '/api/filterlists', { json: request });
  }

  /** Rename and / or replace every value (a full sync). Live at once. */
  updateFilterList(listId: string, request: { name?: string; items?: string[] }): Promise<FilterList> {
    return this.json('PUT', `/api/filterlists/${enc(listId)}`, { json: request });
  }

  /** Add and / or remove some values (ignoring case). Live at once. */
  changeFilterListItems(listId: string, request: { add?: string[]; remove?: string[] }): Promise<FilterList> {
    return this.json('POST', `/api/filterlists/${enc(listId)}/items`, { json: request });
  }

  /** To the recycle bin; refused (409, `body.usedBy`) while a filter uses it. */
  async deleteFilterList(listId: string): Promise<void> {
    await this.send('DELETE', `/api/filterlists/${enc(listId)}`);
  }

  // ── Skins ───────────────────────────────────────────────────────────────────

  listSkins(options: { includeUnpublished?: boolean } = {}): Promise<JsonObject[]> {
    return this.json('GET', '/api/skins', { query: { includeUnpublished: options.includeUnpublished || undefined } });
  }

  getSkin(skinId: string): Promise<JsonObject> {
    return this.json('GET', `/api/skins/${enc(skinId)}`);
  }

  /** `content` must contain {{{body}}}. */
  createSkin(request: { name: string; content: string; publish?: boolean }): Promise<JsonObject> {
    return this.json('POST', '/api/skins', { json: request });
  }

  updateSkin(skinId: string, request: { name?: string; content?: string }): Promise<JsonObject> {
    return this.json('PUT', `/api/skins/${enc(skinId)}`, { json: request });
  }

  publishSkin(skinId: string): Promise<JsonObject> {
    return this.json('POST', `/api/skins/${enc(skinId)}/publish`);
  }

  unpublishSkin(skinId: string, options: { force?: boolean } = {}): Promise<JsonObject> {
    return this.json('POST', `/api/skins/${enc(skinId)}/unpublish`, { query: { force: options.force || undefined } });
  }

  revertSkin(skinId: string, versionId: number): Promise<JsonObject> {
    return this.json('POST', `/api/skins/${enc(skinId)}/revert`, { json: { versionId } });
  }

  async deleteSkin(skinId: string): Promise<void> {
    await this.send('DELETE', `/api/skins/${enc(skinId)}`);
  }

  // ── Usage and embedding ─────────────────────────────────────────────────────

  /** The plan and this month's usage (Starter, Growth and Business plans). */
  getUsage(): Promise<UsageSummary> {
    return this.json('GET', '/api/usage');
  }

  /** Renders per template and alternative — how an A/B test's traffic split (Starter, Growth and Business plans). */
  getTemplateUsage(options: { templateId?: string; from?: Date | string; to?: Date | string } = {}): Promise<TemplateUsageReport> {
    return this.json('GET', '/api/usage/templates', {
      query: { templateId: options.templateId, from: day(options.from), to: day(options.to) },
    });
  }

  /**
   * Open the template editor inside your app (an iframe) for a widget set up in the portal. Fields as in the
   * API reference: widgetId, actor, permission, origin, templateId — or name, jsonModel, pdf, type, content,
   * skinId, skins for a new template. Server-side only.
   */
  async createEmbedSession(fields: { widgetId: string; actor: string; pdf?: PdfInput; jsonModel?: unknown; [field: string]: unknown }): Promise<JsonObject> {
    const form = new FormData();
    for (const [key, value] of Object.entries(fields)) {
      if (value === undefined || value === null) continue;
      if (key === 'pdf') form.append('pdf', blob(value as PdfInput), 'template.pdf');
      else if (key === 'jsonModel' && typeof value !== 'string') form.append(key, JSON.stringify(value));
      else form.append(key, String(value));
    }
    return this.json('POST', '/api/embed-sessions', { form });
  }

  // ── Plumbing ────────────────────────────────────────────────────────────────

  private async json<T>(method: string, path: string, options: RequestOptions = {}): Promise<T> {
    const response = await this.send(method, path, options);
    const text = await response.text();
    return (text ? JSON.parse(text) : undefined) as T;
  }

  private async send(method: string, path: string, options: RequestOptions = {}): Promise<Response> {
    const url = new URL(this.baseUrl + path);
    for (const [key, value] of Object.entries(options.query ?? {}))
      if (value !== undefined && value !== null && value !== '') url.searchParams.set(key, String(value));

    for (let attempt = 0; ; attempt++) {
      const headers: Record<string, string> = { 'X-Api-Key': this.apiKey, 'User-Agent': `renderapi-node/${VERSION}` };
      let body: RequestInit['body'];
      if (options.form) body = options.form;
      else if (options.json !== undefined) {
        headers['Content-Type'] = 'application/json';
        body = JSON.stringify(options.json);
      }

      const timeout = AbortSignal.timeout(this.timeoutMs);
      const signal = options.signal ? anySignal([options.signal, timeout]) : timeout;
      const response = await this.fetchImpl(url, { method, headers, body, signal });
      if (response.ok) return response;

      const error = await errorFrom(response);
      const gateway = method === 'GET' && [502, 503, 504].includes(response.status);
      const rateLimited = response.status === 429 && error.title !== 'Monthly render limit reached';
      if (attempt < this.maxRetries && (gateway || rateLimited)) {
        await sleep(Math.min((error.retryAfter ?? 2 ** attempt) * 1000, 30_000), options.signal);
        continue;
      }
      throw error;
    }
  }
}

// ── Webhooks ──────────────────────────────────────────────────────────────────

/**
 * True when `signatureHeader` (X-Webhook-Signature: "sha256=<hex>") is the HMAC-SHA256 of the exact raw
 * request body with your webhook's secret. Pass the raw bytes or string, before any JSON parsing.
 */
export function verifyWebhookSignature(rawBody: string | Uint8Array, signatureHeader: string | null | undefined, secret: string): boolean {
  if (!signatureHeader || !secret) return false;
  const given = signatureHeader.trim().replace(/^sha256=/i, '').toLowerCase();
  const expected = createHmac('sha256', secret).update(rawBody).digest('hex');
  const a = Buffer.from(given, 'utf8');
  const b = Buffer.from(expected, 'utf8');
  return a.length === b.length && timingSafeEqual(a, b);
}

// ── Helpers ───────────────────────────────────────────────────────────────────

function enc(id: string): string {
  if (!id) throw new Error('An id is needed.');
  return encodeURIComponent(id);
}

function expect(output: RenderOutput, type: RenderOutput['type'], templateId: string): RenderOutput {
  if (output.type !== type)
    throw new Error(`Template ${templateId} rendered ${output.type}, not ${type}: use ${({ text: 'renderText', pdf: 'renderPdf', boolean: 'evaluate' })[output.type]}.`);
  return output;
}

function variantOf(headers: Headers): RenderVariant | null {
  const alternative = headers.get('x-renderapi-alternative');
  if (alternative === null) return null;
  return {
    alternative: decodeURIComponent(alternative),
    isDefault: (headers.get('x-renderapi-alternative-default') ?? '').toLowerCase() === 'true',
    version: headers.get('x-renderapi-version'),
  };
}

function listHeader(value: string | null): string[] {
  return value ? value.split(',').map((v) => decodeURIComponent(v.trim())) : [];
}

function blob(pdf: PdfInput): Blob {
  return pdf instanceof Blob ? pdf : new Blob([pdf as BlobPart], { type: 'application/pdf' });
}

function docxBlob(docx: PdfInput): Blob {
  return docx instanceof Blob ? docx : new Blob([docx as BlobPart], { type: 'application/vnd.openxmlformats-officedocument.wordprocessingml.document' });
}

async function imageText(image: ImageInput): Promise<string> {
  return typeof image === 'string' ? image : base64(image);
}

async function base64(pdf: PdfInput): Promise<string> {
  const bytes = pdf instanceof Blob ? new Uint8Array(await pdf.arrayBuffer()) : pdf instanceof ArrayBuffer ? new Uint8Array(pdf) : pdf;
  return Buffer.from(bytes).toString('base64');
}

function appendWatermark(form: FormData, watermark: Watermark | undefined): void {
  if (!watermark) return;
  form.append('watermark', watermark.text);
  if (watermark.color) form.append('watermarkColor', watermark.color);
  if (watermark.opacity !== undefined) form.append('watermarkOpacity', String(watermark.opacity));
}

function day(value: Date | string | undefined): string | undefined {
  if (value === undefined) return undefined;
  return value instanceof Date ? value.toISOString().slice(0, 10) : value;
}

async function errorFrom(response: Response): Promise<RenderApiError> {
  const text = await response.text().catch(() => '');
  let body: unknown = text;
  try { body = text ? JSON.parse(text) : undefined; } catch { /* not JSON */ }
  const b = (typeof body === 'object' && body !== null ? body : {}) as Record<string, unknown>;
  const errors = Array.isArray(b.errors) ? b.errors.map(String)
    : b.errors && typeof b.errors === 'object' ? Object.entries(b.errors as Record<string, unknown>).flatMap(([field, messages]) =>
      (Array.isArray(messages) ? messages : [messages]).map((m) => `${field}: ${m}`)) : [];
  const title = typeof b.title === 'string' ? b.title : null;
  const detail = typeof b.detail === 'string' ? b.detail : typeof b.message === 'string' ? b.message : typeof b.error === 'string' ? b.error : null;
  const message = [detail ?? title ?? (typeof body === 'string' && body ? body.slice(0, 500) : `HTTP ${response.status}`), ...errors].join('\n  ');
  const retryAfter = Number(response.headers.get('retry-after'));
  return new RenderApiError(response.status, `Render API ${response.status}: ${message}`, {
    title,
    errors,
    code: typeof b.code === 'string' ? b.code : null,
    retryAfter: Number.isFinite(retryAfter) && retryAfter > 0 ? retryAfter : null,
    body,
  });
}

function anySignal(signals: AbortSignal[]): AbortSignal {
  const any = (AbortSignal as unknown as { any?: (s: AbortSignal[]) => AbortSignal }).any;
  if (any) return any(signals);
  const controller = new AbortController();
  for (const s of signals) {
    if (s.aborted) { controller.abort(s.reason); break; }
    s.addEventListener('abort', () => controller.abort(s.reason), { once: true });
  }
  return controller.signal;
}

function sleep(ms: number, signal?: AbortSignal): Promise<void> {
  return new Promise((resolve, reject) => {
    const timer = setTimeout(resolve, ms);
    signal?.addEventListener('abort', () => { clearTimeout(timer); reject(signal.reason); }, { once: true });
  });
}
