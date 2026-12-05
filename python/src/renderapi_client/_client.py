from __future__ import annotations

import asyncio
import base64
import hashlib
import hmac
import json as _json
import os
import time
from dataclasses import dataclass, field
from datetime import date, datetime
from pathlib import Path
from typing import IO, Any, Callable, Dict, Generic, List, Mapping, Optional, Sequence, TypeVar, Union
from urllib.parse import quote, unquote

import httpx

DEFAULT_BASE_URL = "https://renderapi.com"
MONTHLY_LIMIT_TITLE = "Monthly render limit reached"

#: A PDF: its bytes, a path, or an open binary file.
PdfInput = Union[bytes, bytearray, memoryview, str, os.PathLike, IO[bytes]]

T = TypeVar("T")


# ── Results and errors ────────────────────────────────────────────────────────


@dataclass(frozen=True)
class RenderVariant:
    """Which alternative and version a render used (from the X-RenderApi-* response headers)."""

    alternative: str
    """The alternative's name ("Default" when no filter or share picked another)."""
    is_default: bool
    version: Optional[str]
    """The published version id rendered, or "draft"."""


@dataclass(frozen=True)
class BooleanResult:
    result: bool
    matched_rule: Optional[str]
    """The first matching rule's name, or None."""


@dataclass(frozen=True)
class RenderOutput:
    """A render's output, whatever the template's type: one of text, pdf or decision is set."""

    type: str  # "text" | "pdf" | "boolean"
    variant: Optional[RenderVariant]
    text: Optional[str] = None
    pdf: Optional[bytes] = None
    decision: Optional[BooleanResult] = None


@dataclass(frozen=True)
class Rendered(Generic[T]):
    value: T
    variant: Optional[RenderVariant]


@dataclass(frozen=True)
class CombinedRenderResult:
    pdf: bytes
    alternatives: List[str] = field(default_factory=list)
    """One per template item, in order: the alternative each used."""
    versions: List[str] = field(default_factory=list)
    """One per template item: the version id each used, or "draft"."""


class RenderApiError(Exception):
    """The API answered with an error. ``str(error)`` is written to be shown; ``errors`` name the fields."""

    def __init__(self, status: int, message: str, *, title: Optional[str] = None, errors: Optional[List[str]] = None,
                 code: Optional[str] = None, retry_after: Optional[float] = None, body: Any = None) -> None:
        super().__init__(message)
        self.status = status
        self.message = message
        self.title = title
        """The problem title (e.g. "Monthly render limit reached", "Plan limit"), if any."""
        self.errors = errors or []
        """One message per problem, each naming the field (validation and strict renders)."""
        self.code = code
        self.retry_after = retry_after
        """Seconds to wait, from Retry-After (429)."""
        self.body = body


# ── Requests ──────────────────────────────────────────────────────────────────


@dataclass
class _Call:
    method: str
    path: str
    params: Dict[str, Any] = field(default_factory=dict)
    json: Any = None
    has_json: bool = False
    data: Optional[Dict[str, Any]] = None  # form fields (lists for repeated fields)
    files: Optional[List[Any]] = None
    parse: Callable[[httpx.Response], Any] = lambda r: _json_or_none(r)


class _Api:
    """Every call, written once: the sync client runs them, the async client awaits them."""

    def _run(self, call: _Call) -> Any:  # pragma: no cover - implemented by each client
        raise NotImplementedError

    # Rendering ------------------------------------------------------------

    def render(self, template_id: str, data: Optional[Mapping[str, Any]] = None, *, draft: bool = False,
               version: Optional[int] = None, strict: bool = False, watermark: Optional[Mapping[str, Any]] = None) -> Any:
        """Render any template. Returns a RenderOutput whose ``type`` says which of text, pdf or decision is set.

        ``strict=True`` refuses data missing fields of the template's JSON model (RenderApiError 400, whose
        ``errors`` name each field) instead of rendering them empty. ``watermark``: {"text", "color", "opacity"}.
        """
        wm = watermark or {}
        return self._run(_Call("POST", f"/api/templates/{_id(template_id)}/render", params={
            "draft": draft or None, "version": version, "strict": strict or None,
            "watermark": wm.get("text"), "watermarkColor": wm.get("color"), "watermarkOpacity": wm.get("opacity"),
        }, json=dict(data or {}), has_json=True, parse=_render_output))

    def render_text(self, template_id: str, data: Optional[Mapping[str, Any]] = None, **options: Any) -> Any:
        """Render a text / HTML template: the merged text."""
        return self._then(self.render(template_id, data, **options), lambda o: _expect(o, "text", template_id).text)

    def render_text_with_variant(self, template_id: str, data: Optional[Mapping[str, Any]] = None, **options: Any) -> Any:
        return self._then(self.render(template_id, data, **options),
                          lambda o: Rendered(_expect(o, "text", template_id).text, o.variant))

    def render_pdf(self, template_id: str, data: Optional[Mapping[str, Any]] = None, **options: Any) -> Any:
        """Render a PDF template: the file's bytes."""
        return self._then(self.render(template_id, data, **options), lambda o: _expect(o, "pdf", template_id).pdf)

    def render_pdf_with_variant(self, template_id: str, data: Optional[Mapping[str, Any]] = None, **options: Any) -> Any:
        return self._then(self.render(template_id, data, **options),
                          lambda o: Rendered(_expect(o, "pdf", template_id).pdf, o.variant))

    def evaluate(self, template_id: str, data: Optional[Mapping[str, Any]] = None, **options: Any) -> Any:
        """Evaluate a boolean (decision) template: a BooleanResult."""
        return self._then(self.render(template_id, data, **options), lambda o: _expect(o, "boolean", template_id).decision)

    def evaluate_with_variant(self, template_id: str, data: Optional[Mapping[str, Any]] = None, **options: Any) -> Any:
        return self._then(self.render(template_id, data, **options),
                          lambda o: Rendered(_expect(o, "boolean", template_id).decision, o.variant))

    def render_combined_pdf(self, items: Sequence[Mapping[str, Any]], *, data: Optional[Mapping[str, Any]] = None,
                            watermark: Optional[Mapping[str, Any]] = None) -> Any:
        """PDF templates, with ready-made PDFs before, after or inside them, into one PDF.

        Items: {"template_id" | "templateId", "data", "draft", "version", "pages", "watermark", "attachments":
        [{"pdf" | "images", "image_layout", "pages", "position", "after_page"}]}, a ready-made {"pdf", "pages"}, or pictures
        {"images": [bytes | Path | base64 / data: URI str, ...], "image_layout": {"paper", "landscape", "margin"}} made into
        pages. Returns a CombinedRenderResult.
        """
        body: Dict[str, Any] = {"items": [_combined_item(i) for i in items]}
        if data is not None:
            body["data"] = dict(data)
        if watermark is not None:
            body["watermark"] = dict(watermark)
        return self._run(_Call("POST", "/api/templates/render-combined", json=body, has_json=True, parse=lambda r: CombinedRenderResult(
            r.content, _list_header(r.headers.get("x-renderapi-alternatives")), _list_header(r.headers.get("x-renderapi-versions")))))

    def render_express_pdf(self, pdf: PdfInput, model: Mapping[str, Any], *, mappings: Optional[Sequence[Mapping[str, Any]]] = None,
                           watermark: Optional[Mapping[str, Any]] = None) -> Any:
        """Fill a PDF's form fields from ``model`` without storing a template (or place values with ``mappings``)."""
        data: Dict[str, Any] = {"model": _json.dumps(model)}
        if mappings is not None:
            data["mappings"] = _json.dumps(_camel(mappings))
        data.update(_watermark_fields(watermark))
        return self._run(_Call("POST", "/api/render/express", data=data, files=[("pdf", ("document.pdf", _read(pdf), "application/pdf"))],
                               parse=lambda r: r.content))

    def render_express_combined_pdf(self, items: Sequence[Mapping[str, Any]], *, watermark: Optional[Mapping[str, Any]] = None) -> Any:
        """Several express PDFs into one. Items: {"pdf", "model", "mappings", "pages"}; no model = included as it is."""
        with_mappings = any(i.get("mappings") for i in items)
        with_pages = any(i.get("pages") for i in items)
        data: Dict[str, Any] = {"models": [_json.dumps(i["model"]) if i.get("model") else "" for i in items]}
        if with_mappings:
            data["mappings"] = [_json.dumps(_camel(i["mappings"])) if i.get("mappings") else "" for i in items]
        if with_pages:
            data["pages"] = [i.get("pages") or "" for i in items]
        data.update(_watermark_fields(watermark))
        files = [("pdfs", (f"document-{n + 1}.pdf", _read(i["pdf"]), "application/pdf")) for n, i in enumerate(items)]
        return self._run(_Call("POST", "/api/render/express-combined", data=data, files=files, parse=lambda r: r.content))

    def list_pdf_form_fields(self, pdf: PdfInput) -> Any:
        """A PDF's form fields — the JSON keys an express render fills. Free."""
        return self._run(_Call("POST", "/api/render/express-fields", files=[("pdf", ("document.pdf", _read(pdf), "application/pdf"))]))

    # Templates -----------------------------------------------------------

    def list_templates(self, *, status: Optional[str] = None) -> Any:
        """status: "published" or "draft"."""
        return self._get("/api/templates", status=status)

    def get_template(self, template_id: str) -> Any:
        return self._get(f"/api/templates/{_id(template_id)}")

    def list_template_versions(self, template_id: str) -> Any:
        """Published versions, newest first; render one with ``version=id``."""
        return self._get(f"/api/templates/{_id(template_id)}/versions")

    def get_template_schema(self, template_id: str, *, draft: bool = False, version: Optional[int] = None) -> Any:
        """The template's JSON model as a JSON Schema (draft 2020-12): the data a render expects, every field
        required — e.g. the structured-output schema for an AI model that writes the data."""
        return self._get(f"/api/templates/{_id(template_id)}/schema", draft=draft or None, version=version)

    def lock_template(self, template_id: str) -> Any:
        return self._post(f"/api/templates/{_id(template_id)}/lock")

    def unlock_template(self, template_id: str) -> Any:
        return self._post(f"/api/templates/{_id(template_id)}/unlock")

    def create_template(self, request: Mapping[str, Any]) -> Any:
        """Text, boolean, or PDF designed in HTML ({"type": "pdf", "source": "html"}). Keys as in the API reference."""
        return self._run(_Call("POST", "/api/templates", json=dict(request), has_json=True))

    def create_pdf_template(self, name: str, pdf: PdfInput, *, json_model: Any = None, layout: Any = None, publish: bool = False) -> Any:
        """A PDF template from your own PDF; returns its layout view (pages, form fields)."""
        data: Dict[str, Any] = {"name": name}
        if json_model is not None:
            data["jsonModel"] = json_model if isinstance(json_model, str) else _json.dumps(json_model)
        if layout is not None:
            data["layout"] = _json.dumps(layout)
        if publish:
            data["publish"] = "true"
        return self._run(_Call("POST", "/api/templates/pdf", data=data, files=[("pdf", ("template.pdf", _read(pdf), "application/pdf"))]))

    def create_word_template(self, name: str, docx: PdfInput, *, json_model: Any = None, publish: bool = False) -> Any:
        """A PDF template designed in Word (a .docx with merge fields); without json_model one is built from the fields."""
        data: Dict[str, Any] = {"name": name}
        if json_model is not None:
            data["jsonModel"] = json_model if isinstance(json_model, str) else _json.dumps(json_model)
        if publish:
            data["publish"] = "true"
        return self._run(_Call("POST", "/api/templates/word", data=data, files=[("docx", ("template.docx", _read(docx), _DOCX))]))

    def replace_template_word(self, template_id: str, docx: PdfInput, *, alternative: Optional[int] = None) -> Any:
        """Replace a Word template's draft .docx."""
        return self._run(_Call("PUT", f"/api/templates/{_id(template_id)}/word", params={"alternative": alternative},
                               files=[("docx", ("template.docx", _read(docx), _DOCX))]))

    def update_template(self, template_id: str, request: Mapping[str, Any]) -> Any:
        """Change the draft; every key is optional."""
        return self._run(_Call("PUT", f"/api/templates/{_id(template_id)}", json=dict(request), has_json=True))

    def get_template_layout(self, template_id: str, *, alternative: Optional[int] = None, version: Optional[int] = None) -> Any:
        return self._get(f"/api/templates/{_id(template_id)}/layout", alternative=alternative, version=version)

    def set_template_layout(self, template_id: str, layout: Any, *, alternative: Optional[int] = None) -> Any:
        return self._run(_Call("PUT", f"/api/templates/{_id(template_id)}/layout", params={"alternative": alternative}, json=layout, has_json=True))

    def replace_template_pdf(self, template_id: str, pdf: PdfInput, *, alternative: Optional[int] = None) -> Any:
        return self._run(_Call("PUT", f"/api/templates/{_id(template_id)}/pdf", params={"alternative": alternative},
                               files=[("pdf", ("template.pdf", _read(pdf), "application/pdf"))]))

    def assign_template_skin(self, template_id: str, skin_id: str, *, alternative_id: Optional[int] = None, all_alternatives: bool = False) -> Any:
        """Set (or with skin_id "" remove) a text template's skin."""
        body: Dict[str, Any] = {"skinId": skin_id}
        if alternative_id is not None:
            body["alternativeId"] = alternative_id
        if all_alternatives:
            body["allAlternatives"] = True
        return self._run(_Call("PUT", f"/api/templates/{_id(template_id)}/skin", json=body, has_json=True))

    def publish_template(self, template_id: str) -> Any:
        return self._post(f"/api/templates/{_id(template_id)}/publish")

    def unpublish_template(self, template_id: str) -> Any:
        return self._post(f"/api/templates/{_id(template_id)}/unpublish")

    def delete_template(self, template_id: str) -> Any:
        """To the recycle bin (restorable in the portal for 7 days)."""
        return self._run(_Call("DELETE", f"/api/templates/{_id(template_id)}", parse=lambda r: None))

    # Shared models and filter lists ---------------------------------------

    def list_models(self) -> Any:
        return self._get("/api/models")

    def get_model(self, model_id: str) -> Any:
        return self._get(f"/api/models/{_id(model_id)}")

    def list_filter_lists(self) -> Any:
        return self._get("/api/filterlists")

    def get_filter_list(self, list_id: str) -> Any:
        return self._get(f"/api/filterlists/{_id(list_id)}")

    def create_filter_list(self, name: str, items: Sequence[str]) -> Any:
        return self._run(_Call("POST", "/api/filterlists", json={"name": name, "items": list(items)}, has_json=True))

    def update_filter_list(self, list_id: str, *, name: Optional[str] = None, items: Optional[Sequence[str]] = None) -> Any:
        """Rename and / or replace every value (a full sync). Live at once."""
        body: Dict[str, Any] = {}
        if name is not None:
            body["name"] = name
        if items is not None:
            body["items"] = list(items)
        return self._run(_Call("PUT", f"/api/filterlists/{_id(list_id)}", json=body, has_json=True))

    def change_filter_list_items(self, list_id: str, *, add: Sequence[str] = (), remove: Sequence[str] = ()) -> Any:
        """Add and / or remove some values (ignoring case). Live at once."""
        return self._run(_Call("POST", f"/api/filterlists/{_id(list_id)}/items", json={"add": list(add), "remove": list(remove)}, has_json=True))

    def delete_filter_list(self, list_id: str) -> Any:
        """To the recycle bin; refused (409, ``body["usedBy"]``) while a filter uses it."""
        return self._run(_Call("DELETE", f"/api/filterlists/{_id(list_id)}", parse=lambda r: None))

    # Skins ---------------------------------------------------------------

    def list_skins(self, *, include_unpublished: bool = False) -> Any:
        return self._get("/api/skins", includeUnpublished=include_unpublished or None)

    def get_skin(self, skin_id: str) -> Any:
        return self._get(f"/api/skins/{_id(skin_id)}")

    def create_skin(self, name: str, content: str, *, publish: bool = False) -> Any:
        """``content`` must contain {{{body}}}."""
        return self._run(_Call("POST", "/api/skins", json={"name": name, "content": content, "publish": publish}, has_json=True))

    def update_skin(self, skin_id: str, *, name: Optional[str] = None, content: Optional[str] = None) -> Any:
        body = {k: v for k, v in (("name", name), ("content", content)) if v is not None}
        return self._run(_Call("PUT", f"/api/skins/{_id(skin_id)}", json=body, has_json=True))

    def publish_skin(self, skin_id: str) -> Any:
        return self._post(f"/api/skins/{_id(skin_id)}/publish")

    def unpublish_skin(self, skin_id: str, *, force: bool = False) -> Any:
        return self._run(_Call("POST", f"/api/skins/{_id(skin_id)}/unpublish", params={"force": force or None}))

    def revert_skin(self, skin_id: str, version_id: int) -> Any:
        return self._run(_Call("POST", f"/api/skins/{_id(skin_id)}/revert", json={"versionId": version_id}, has_json=True))

    def delete_skin(self, skin_id: str) -> Any:
        return self._run(_Call("DELETE", f"/api/skins/{_id(skin_id)}", parse=lambda r: None))

    # Usage and embedding --------------------------------------------------

    def get_usage(self) -> Any:
        """The plan and this month's usage (Starter, Growth and Business plans)."""
        return self._get("/api/usage")

    def get_template_usage(self, *, template_id: Optional[str] = None, from_date: Union[date, str, None] = None,
                           to_date: Union[date, str, None] = None) -> Any:
        """Renders per template and alternative — how an A/B test's traffic split (Starter, Growth and Business plans)."""
        return self._get("/api/usage/templates", templateId=template_id, **{"from": _day(from_date), "to": _day(to_date)})

    def create_embed_session(self, widget_id: str, actor: str, *, pdf: Optional[PdfInput] = None, **fields: Any) -> Any:
        """Open the template editor inside your app (an iframe). Other fields as in the API reference
        (permission, origin, templateId, or name, jsonModel, type, content, skinId, skins). Server-side only."""
        data: Dict[str, Any] = {"widgetId": widget_id, "actor": actor}
        for key, value in fields.items():
            if value is None:
                continue
            data[key] = value if isinstance(value, str) else _json.dumps(value) if isinstance(value, (dict, list)) else str(value).lower() if isinstance(value, bool) else str(value)
        files = [("pdf", ("template.pdf", _read(pdf), "application/pdf"))] if pdf is not None else None
        return self._run(_Call("POST", "/api/embed-sessions", data=data, files=files))

    # Helpers -------------------------------------------------------------

    def _get(self, path: str, **params: Any) -> Any:
        return self._run(_Call("GET", path, params=params))

    def _post(self, path: str) -> Any:
        return self._run(_Call("POST", path))

    def _then(self, result: Any, fn: Callable[[Any], Any]) -> Any:
        return fn(result)


class RenderApi(_Api):
    """Render API client (synchronous). Use as a context manager, or call ``close()``.

    api_key defaults to the RENDERAPI_KEY environment variable; base_url to https://renderapi.com.
    Requests the rate limiter refused (429) are retried after Retry-After, up to ``max_retries``;
    the monthly render limit isn't.
    """

    def __init__(self, api_key: Optional[str] = None, *, base_url: Optional[str] = None, timeout: float = 60.0,
                 max_retries: int = 2, http_client: Optional[httpx.Client] = None) -> None:
        self._key, self._base = _settings(api_key, base_url)
        self._max_retries = max_retries
        self._owns = http_client is None
        self._http = http_client or httpx.Client(timeout=timeout)

    def close(self) -> None:
        if self._owns:
            self._http.close()

    def __enter__(self) -> "RenderApi":
        return self

    def __exit__(self, *_: Any) -> None:
        self.close()

    def _run(self, call: _Call) -> Any:
        attempt = 0
        while True:
            response = self._http.request(**_request_args(self._base, self._key, call))
            if response.is_success:
                return call.parse(response)
            error = _error_from(response)
            if attempt < self._max_retries and _should_retry(call.method, response.status_code, error):
                time.sleep(_delay(error, attempt))
                attempt += 1
                continue
            raise error


class AsyncRenderApi(_Api):
    """The same calls as RenderApi, for asyncio: ``await api.render_text(...)``.
    Use ``async with``, or call ``await aclose()``."""

    def __init__(self, api_key: Optional[str] = None, *, base_url: Optional[str] = None, timeout: float = 60.0,
                 max_retries: int = 2, http_client: Optional[httpx.AsyncClient] = None) -> None:
        self._key, self._base = _settings(api_key, base_url)
        self._max_retries = max_retries
        self._owns = http_client is None
        self._http = http_client or httpx.AsyncClient(timeout=timeout)

    async def aclose(self) -> None:
        if self._owns:
            await self._http.aclose()

    async def __aenter__(self) -> "AsyncRenderApi":
        return self

    async def __aexit__(self, *_: Any) -> None:
        await self.aclose()

    async def _run(self, call: _Call) -> Any:  # type: ignore[override]
        attempt = 0
        while True:
            response = await self._http.request(**_request_args(self._base, self._key, call))
            if response.is_success:
                return call.parse(response)
            error = _error_from(response)
            if attempt < self._max_retries and _should_retry(call.method, response.status_code, error):
                await asyncio.sleep(_delay(error, attempt))
                attempt += 1
                continue
            raise error

    async def _then(self, result: Any, fn: Callable[[Any], Any]) -> Any:  # type: ignore[override]
        return fn(await result)


# ── Webhooks ──────────────────────────────────────────────────────────────────


def verify_webhook_signature(raw_body: Union[bytes, str], signature_header: Optional[str], secret: str) -> bool:
    """True when ``signature_header`` (X-Webhook-Signature: "sha256=<hex>") is the HMAC-SHA256 of the exact
    raw request body with your webhook's secret. Pass the raw body, before any JSON parsing."""
    if not signature_header or not secret:
        return False
    given = signature_header.strip()
    if given.lower().startswith("sha256="):
        given = given[7:]
    body = raw_body.encode("utf-8") if isinstance(raw_body, str) else raw_body
    expected = hmac.new(secret.encode("utf-8"), body, hashlib.sha256).hexdigest()
    return hmac.compare_digest(given.lower().encode("utf-8"), expected.encode("utf-8"))


# ── Plumbing ──────────────────────────────────────────────────────────────────


def _settings(api_key: Optional[str], base_url: Optional[str]) -> "tuple[str, str]":
    key = api_key or os.environ.get("RENDERAPI_KEY")
    if not key:
        raise ValueError("An API key is needed: pass api_key or set RENDERAPI_KEY.")
    base = (base_url or os.environ.get("RENDERAPI_BASE_URL") or DEFAULT_BASE_URL).rstrip("/")
    return key, base


def _request_args(base: str, key: str, call: _Call) -> Dict[str, Any]:
    from . import __version__

    params = {k: _query_value(v) for k, v in call.params.items() if v is not None and v != ""}
    args: Dict[str, Any] = {
        "method": call.method,
        "url": base + call.path,
        "params": params,
        "headers": {"X-Api-Key": key, "User-Agent": f"renderapi-python/{__version__}"},
    }
    if call.has_json:
        args["content"] = _json.dumps(call.json).encode("utf-8")
        args["headers"]["Content-Type"] = "application/json"
    if call.data is not None:
        args["data"] = call.data
    if call.files is not None:
        args["files"] = call.files
    return args


def _query_value(value: Any) -> str:
    return ("true" if value else "false") if isinstance(value, bool) else str(value)


def _should_retry(method: str, status: int, error: RenderApiError) -> bool:
    if status == 429:
        return error.title != MONTHLY_LIMIT_TITLE
    return method == "GET" and status in (502, 503, 504)


def _delay(error: RenderApiError, attempt: int) -> float:
    return min(error.retry_after if error.retry_after is not None else 2.0 ** attempt, 30.0)


def _json_or_none(response: httpx.Response) -> Any:
    return response.json() if response.content else None


def _render_output(response: httpx.Response) -> RenderOutput:
    variant = _variant_of(response.headers)
    kind = response.headers.get("content-type", "")
    if kind.startswith("application/pdf"):
        return RenderOutput("pdf", variant, pdf=response.content)
    if kind.startswith("application/json"):
        body = response.json()
        return RenderOutput("boolean", variant, decision=BooleanResult(bool(body.get("result")), body.get("matchedRule")))
    return RenderOutput("text", variant, text=response.text)


def _variant_of(headers: httpx.Headers) -> Optional[RenderVariant]:
    alternative = headers.get("x-renderapi-alternative")
    if alternative is None:
        return None
    return RenderVariant(unquote(alternative), headers.get("x-renderapi-alternative-default", "").lower() == "true",
                         headers.get("x-renderapi-version"))


def _expect(output: RenderOutput, kind: str, template_id: str) -> RenderOutput:
    if output.type != kind:
        method = {"text": "render_text", "pdf": "render_pdf", "boolean": "evaluate"}[output.type]
        raise TypeError(f"Template {template_id} rendered {output.type}, not {kind}: use {method}.")
    return output


def _list_header(value: Optional[str]) -> List[str]:
    return [unquote(v.strip()) for v in value.split(",")] if value else []


def _id(value: str) -> str:
    if not value:
        raise ValueError("An id is needed.")
    return quote(str(value), safe="")


_DOCX = "application/vnd.openxmlformats-officedocument.wordprocessingml.document"


def _read(pdf: PdfInput) -> bytes:
    if isinstance(pdf, (bytes, bytearray, memoryview)):
        return bytes(pdf)
    if isinstance(pdf, (str, os.PathLike)):
        return Path(pdf).read_bytes()
    return pdf.read()


_SNAKE = {"template_id": "templateId", "after_page": "afterPage", "json_property_path": "jsonPropertyPath",
          "field_name": "fieldName", "font_size": "fontSize", "image_layout": "imageLayout"}


def _camel(value: Any) -> Any:
    if isinstance(value, Mapping):
        return {_SNAKE.get(k, k): _camel(v) for k, v in value.items()}
    if isinstance(value, (list, tuple)):
        return [_camel(v) for v in value]
    return value


def _combined_item(item: Mapping[str, Any]) -> Dict[str, Any]:
    out: Dict[str, Any] = {}
    for key, value in _camel(dict(item)).items():
        if value is None:
            continue
        if key == "pdf":
            value = base64.b64encode(_read(item["pdf"])).decode("ascii")
        elif key == "images":
            value = [_image_text(i) for i in value]
        elif key == "attachments":
            value = [{**a, "images": [_image_text(i) for i in a["images"]]} if "images" in a
                     else {**a, "pdf": base64.b64encode(_read(a["pdf"])).decode("ascii")} for a in value]
        out[key] = value
    return out


def _image_text(image: Any) -> str:
    """A picture as the API takes it: a str is base64 or a data: URI already; bytes, a pathlib.Path or a file become base64."""
    if isinstance(image, str):
        return image
    return base64.b64encode(_read(image)).decode("ascii")


def _watermark_fields(watermark: Optional[Mapping[str, Any]]) -> Dict[str, str]:
    if not watermark:
        return {}
    fields = {"watermark": str(watermark["text"])}
    if watermark.get("color"):
        fields["watermarkColor"] = str(watermark["color"])
    if watermark.get("opacity") is not None:
        fields["watermarkOpacity"] = str(watermark["opacity"])
    return fields


def _day(value: Union[date, str, None]) -> Optional[str]:
    if value is None:
        return None
    if isinstance(value, datetime):
        return value.date().isoformat()
    return value.isoformat() if isinstance(value, date) else value


def _error_from(response: httpx.Response) -> RenderApiError:
    text = response.text
    body: Any = text
    try:
        body = _json.loads(text) if text else None
    except ValueError:
        pass
    b = body if isinstance(body, dict) else {}
    raw = b.get("errors")
    if isinstance(raw, list):
        errors = [str(e) for e in raw]
    elif isinstance(raw, dict):
        errors = [f"{k}: {m}" for k, v in raw.items() for m in (v if isinstance(v, list) else [v])]
    else:
        errors = []
    title = b.get("title") if isinstance(b.get("title"), str) else None
    detail = next((b[k] for k in ("detail", "message", "error") if isinstance(b.get(k), str)), None)
    head = detail or title or (text[:500] if isinstance(body, str) and text else f"HTTP {response.status_code}")
    message = "\n  ".join([head, *errors])
    retry_after: Optional[float] = None
    try:
        retry_after = float(response.headers.get("retry-after", ""))
        if retry_after <= 0:
            retry_after = None
    except ValueError:
        pass
    return RenderApiError(response.status_code, f"Render API {response.status_code}: {message}", title=title, errors=errors,
                          code=b.get("code") if isinstance(b.get("code"), str) else None, retry_after=retry_after, body=body)
