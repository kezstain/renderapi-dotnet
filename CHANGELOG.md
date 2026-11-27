# Changelog

## 1.0.0

First public release.

- Render text, boolean and PDF templates; text and boolean render locally from a cached bundle.
- Template cache: no network call while fresh, a change check after `CacheDuration`, and the
  last good copy keeps rendering when the API can't be reached.
- Express PDF rendering (fill an uploaded PDF without a stored template), form-field listing,
  shared models, skins, embed-editor sessions and optional usage reporting.
