"""The official Python client for Render API (https://renderapi.com).

Render PDF, text / HTML email and true / false decision templates from JSON, and manage templates,
skins and filter lists. ``RenderApi`` is synchronous, ``AsyncRenderApi`` the same calls for asyncio.
"""

from ._client import (
    AsyncRenderApi,
    BooleanResult,
    CombinedRenderResult,
    RenderApi,
    RenderApiError,
    RenderOutput,
    RenderVariant,
    Rendered,
    verify_webhook_signature,
)

__version__ = "1.0.0"

__all__ = [
    "AsyncRenderApi",
    "BooleanResult",
    "CombinedRenderResult",
    "RenderApi",
    "RenderApiError",
    "RenderOutput",
    "RenderVariant",
    "Rendered",
    "verify_webhook_signature",
    "__version__",
]
