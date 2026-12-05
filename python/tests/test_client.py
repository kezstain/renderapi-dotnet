# No network or API key needed: every test answers from httpx.MockTransport.
import asyncio
import hashlib
import hmac
import json
from datetime import date

import httpx
import pytest

from renderapi_client import AsyncRenderApi, RenderApi, RenderApiError, RenderVariant, verify_webhook_signature


def fake(*responses):
    calls = []
    queue = list(responses)

    def handler(request: httpx.Request) -> httpx.Response:
        calls.append(request)
        return queue.pop(0)

    api = RenderApi("test-key", base_url="https://api.example/", http_client=httpx.Client(transport=httpx.MockTransport(handler)))
    return api, calls


def pdf_response(content=b"%PDF", headers=None):
    return httpx.Response(200, content=content, headers={"content-type": "application/pdf", **(headers or {})})


def form_of(request: httpx.Request) -> str:
    return request.read().decode("latin-1")


def test_renders_text_with_the_key_the_options_as_query_and_the_data_as_body():
    api, calls = fake(httpx.Response(200, text="Hello Jane", headers={
        "content-type": "text/plain", "x-renderapi-alternative": "Gold%20customers",
        "x-renderapi-alternative-default": "false", "x-renderapi-version": "12"}))
    out = api.render_text_with_variant("abc", {"Name": "Jane"}, version=12, strict=True)

    assert out.value == "Hello Jane"
    assert out.variant == RenderVariant("Gold customers", False, "12")
    request = calls[0]
    assert request.method == "POST"
    assert str(request.url) == "https://api.example/api/templates/abc/render?version=12&strict=true"
    assert request.headers["X-Api-Key"] == "test-key"
    assert request.headers["Content-Type"] == "application/json"
    assert json.loads(request.content) == {"Name": "Jane"}


def test_renders_a_pdf_with_a_watermark():
    api, calls = fake(pdf_response())
    assert api.render_pdf("inv", draft=True, watermark={"text": "DRAFT", "color": "#CC0000", "opacity": 0.3}) == b"%PDF"
    q = calls[0].url.params
    assert (q["draft"], q["watermark"], q["watermarkColor"], q["watermarkOpacity"]) == ("true", "DRAFT", "#CC0000", "0.3")


def test_evaluates_a_decision_template():
    api, _ = fake(httpx.Response(200, json={"result": True, "matchedRule": "VIP"}))
    decision = api.evaluate("rule", {"Spend": 900})
    assert (decision.result, decision.matched_rule) == (True, "VIP")


def test_says_which_method_to_use_when_the_template_is_another_type():
    api, _ = fake(httpx.Response(200, text="text", headers={"content-type": "text/html"}))
    with pytest.raises(TypeError, match="rendered text, not pdf: use render_text"):
        api.render_pdf("abc")


def test_a_refused_strict_render_names_each_field():
    api, _ = fake(httpx.Response(400, json={"message": "The data doesn't fit the template's JSON model (strict=true); nothing was rendered.",
                                            "errors": ["Customer.Email: missing."]}))
    with pytest.raises(RenderApiError) as caught:
        api.render_text("abc", {}, strict=True)

    assert caught.value.status == 400
    assert caught.value.errors == ["Customer.Email: missing."]
    assert "nothing was rendered" in str(caught.value) and "Customer.Email: missing." in str(caught.value)


def test_validation_problem_details_become_one_error_per_field():
    api, _ = fake(httpx.Response(400, json={"title": "One or more validation errors occurred.", "errors": {"Name": ["The Name field is required."]}}))
    with pytest.raises(RenderApiError) as caught:
        api.create_template({"name": "", "type": "text"})
    assert caught.value.title == "One or more validation errors occurred."
    assert caught.value.errors == ["Name: The Name field is required."]


def test_retries_a_rate_limited_request_after_retry_after():
    api, calls = fake(httpx.Response(429, json={"title": "Too many requests"}, headers={"retry-after": "0.01"}),
                      httpx.Response(200, text="ok", headers={"content-type": "text/plain"}))
    assert api.render_text("abc") == "ok"
    assert len(calls) == 2


def test_does_not_retry_the_monthly_render_limit():
    api, calls = fake(httpx.Response(429, json={"title": "Monthly render limit reached", "detail": "Resets on 1 January."}, headers={"retry-after": "1"}))
    with pytest.raises(RenderApiError) as caught:
        api.render_text("abc")
    assert len(calls) == 1
    assert caught.value.retry_after == 1
    assert "Resets on 1 January" in str(caught.value)


def test_combined_pdfs_send_ready_made_pdfs_as_base64_and_read_each_items_variant(tmp_path):
    cover = tmp_path / "cover.pdf"
    cover.write_bytes(b"AB")
    api, calls = fake(pdf_response(b"x", {"x-renderapi-alternatives": "Default,Plan%20B", "x-renderapi-versions": "4,draft"}))
    result = api.render_combined_pdf([
        {"pdf": cover, "pages": "1"},
        {"template_id": "inv", "attachments": [{"pdf": b"C", "after_page": 1}]},
    ], data={"Order": 1})

    assert result.alternatives == ["Default", "Plan B"]
    assert result.versions == ["4", "draft"]
    assert json.loads(calls[0].content) == {
        "data": {"Order": 1},
        "items": [{"pdf": "QUI=", "pages": "1"}, {"templateId": "inv", "attachments": [{"pdf": "Qw==", "afterPage": 1}]}],
    }


def test_express_renders_post_the_pdf_model_and_mappings_as_a_form():
    api, calls = fake(pdf_response())
    api.render_express_pdf(b"%PDF-1", {"Name": "Jane"}, mappings=[{"json_property_path": "Name", "x": 10}], watermark={"text": "COPY"})

    request = calls[0]
    body = form_of(request)
    assert request.url.path == "/api/render/express"
    assert request.headers["content-type"].startswith("multipart/form-data")
    assert '{"Name": "Jane"}' in body
    assert '[{"jsonPropertyPath": "Name", "x": 10}]' in body
    assert 'name="watermark"' in body and "COPY" in body
    assert 'name="pdf"; filename="document.pdf"' in body and "%PDF-1" in body


def test_combined_express_renders_send_parallel_arrays():
    api, calls = fake(pdf_response())
    api.render_express_combined_pdf([{"pdf": b"1", "model": {"A": 1}}, {"pdf": b"2", "pages": "2-"}])

    body = form_of(calls[0])
    assert body.count('name="pdfs"') == 2
    assert body.count('name="models"') == 2
    assert body.count('name="pages"') == 2
    assert 'name="mappings"' not in body


def test_template_usage_asks_for_the_range_as_dates():
    api, calls = fake(httpx.Response(200, json={"from": "2026-11-01", "to": "2026-11-30", "templates": []}))
    api.get_template_usage(template_id="abc", from_date=date(2026, 11, 1), to_date="2026-11-30")
    assert calls[0].url.query == b"templateId=abc&from=2026-11-01&to=2026-11-30"


def test_management_calls_use_the_documented_routes():
    api, calls = fake(*[httpx.Response(200, json={})] * 3, httpx.Response(204), *[httpx.Response(200, json={})] * 2)
    api.list_templates(status="draft")
    api.change_filter_list_items("fl1", add=["x"])
    api.unpublish_skin("s1", force=True)
    assert api.delete_template("t 1") is None
    api.set_template_layout("t1", {"fields": []}, alternative=3)
    api.assign_template_skin("t1", "s1", all_alternatives=True)

    assert [f"{c.method} {c.url.raw_path.decode()}" for c in calls] == [
        "GET /api/templates?status=draft",
        "POST /api/filterlists/fl1/items",
        "POST /api/skins/s1/unpublish?force=true",
        "DELETE /api/templates/t%201",
        "PUT /api/templates/t1/layout?alternative=3",
        "PUT /api/templates/t1/skin",
    ]
    assert json.loads(calls[5].content) == {"skinId": "s1", "allAlternatives": True}


def test_needs_an_api_key(monkeypatch):
    monkeypatch.delenv("RENDERAPI_KEY", raising=False)
    with pytest.raises(ValueError, match="API key"):
        RenderApi()


def test_the_async_client_makes_the_same_calls():
    calls = []

    def handler(request):
        calls.append(request)
        if len(calls) == 1:
            return httpx.Response(429, json={}, headers={"retry-after": "0.01"})
        return httpx.Response(200, text="Hi", headers={"content-type": "text/plain", "x-renderapi-alternative": "B"})

    async def run():
        async with AsyncRenderApi("k", base_url="https://api.example", http_client=httpx.AsyncClient(transport=httpx.MockTransport(handler))) as api:
            return await api.render_text_with_variant("abc", {"A": 1})

    out = asyncio.run(run())
    assert out.value == "Hi" and out.variant.alternative == "B"
    assert len(calls) == 2


def test_verifies_webhook_signatures():
    body = b'{"event":"template.published"}'
    signature = "sha256=" + hmac.new(b"whsec", body, hashlib.sha256).hexdigest()

    assert verify_webhook_signature(body, signature, "whsec")
    assert verify_webhook_signature(body.decode(), "SHA256=" + signature[7:].upper(), "whsec")
    assert not verify_webhook_signature(body + b" ", signature, "whsec")
    assert not verify_webhook_signature(body, "sha256=00", "whsec")
    assert not verify_webhook_signature(body, None, "whsec")


def test_asks_for_a_templates_schema():
    api, calls = fake(httpx.Response(200, json={"type": "object", "required": ["Name"]}))
    assert api.get_template_schema("abc", version=4)["required"] == ["Name"]
    assert str(calls[0].url) == "https://api.example/api/templates/abc/schema?version=4"


def test_word_templates_upload_the_docx():
    api, calls = fake(httpx.Response(200, json={"id": "w1", "pdfSource": "word"}), httpx.Response(200, json={"id": "w1"}))
    assert api.create_word_template("Invoice", b"PK\x03\x04", publish=True)["pdfSource"] == "word"
    api.replace_template_word("w1", b"PK\x03\x04", alternative=2)

    body = form_of(calls[0])
    assert calls[0].url.path == "/api/templates/word"
    assert 'name="docx"; filename="template.docx"' in body and "wordprocessingml" in body
    assert 'name="publish"' in body and 'name="jsonModel"' not in body
    assert f"{calls[1].method} {calls[1].url.raw_path.decode()}" == "PUT /api/templates/w1/word?alternative=2"


def test_combined_pdfs_send_pictures_as_base64(tmp_path):
    photo = tmp_path / "scan.png"
    photo.write_bytes(b"\x89PNG")
    api, calls = fake(pdf_response())
    api.render_combined_pdf([
        {"images": [photo, "data:image/png;base64,AAAA"], "image_layout": {"paper": "A4", "margin": 5}},
        {"template_id": "inv", "attachments": [{"images": [b"\xff\xd8\xff"], "after_page": 1}]},
    ])
    assert json.loads(calls[0].content)["items"] == [
        {"images": ["iVBORw==", "data:image/png;base64,AAAA"], "imageLayout": {"paper": "A4", "margin": 5}},
        {"templateId": "inv", "attachments": [{"images": ["/9j/"], "afterPage": 1}]},
    ]
