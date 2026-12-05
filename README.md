# Render API SDKs

The official clients for [Render API](https://renderapi.com): render PDF, text/email and
true/false decision templates from JSON.

| | Package | Folder |
|---|---|---|
| .NET | [`RenderApi.Client`](https://www.nuget.org/packages/RenderApi.Client) | `src/`, below |
| Node.js / TypeScript | [`@renderapi/client`](https://www.npmjs.com/package/@renderapi/client) | [`node/`](node/README.md) |
| Python | [`renderapi-client`](https://pypi.org/project/renderapi-client/) | [`python/`](python/README.md) |

The Node.js and Python clients render through the API; the .NET client can also render text and
boolean templates locally. Guide for Node.js and Python:
[renderapi.com/guides/node-python-clients](https://renderapi.com/guides/node-python-clients).

## .NET

```bash
dotnet add package RenderApi.Client
```

- **Text and boolean templates render locally** from a cached copy of the template: no network
  call per render, and local renders don't count towards your plan (each template download
  counts a tenth of a render; it's downloaded again only after the template changes).
- **PDFs render on Render API's servers** through the same interface.
- **Keeps working if the API can't be reached**, using the last copy of each template it
  downloaded.
- Targets .NET 8 and .NET 10.

Usage, options and examples: [the package README](src/RenderApi.Client/README.md) and the
[.NET client guide](https://renderapi.com/guides/dotnet-client). API reference:
[renderapi.com/swagger](https://renderapi.com/swagger).

## What's in this repository

| Path | |
|---|---|
| `src/RenderApi.Client` | The `RenderApi.Client` package: API calls, template cache, local rendering, usage reporting |
| `src/RenderApi.Core` | The rendering engine shared with the Render API service: Handlebars text rendering, filter expressions, API models. Shipped inside the package |
| `tests/RenderApi.Client.Tests` | Unit tests (no network or API key needed) |
| `node` | The Node.js client (TypeScript) and its tests |
| `python` | The Python client and its tests |
| `js` | The filter expression language in JavaScript, for browsers |

The filter expression engine here is the same code the service uses, so a filter behaves
identically whether a template renders locally or through the API. The syntax is documented in
the [filter expression reference](https://renderapi.com/guides/filter-expressions).

## Building

```bash
dotnet test RenderApi.Sdk.slnx
```

Needs the .NET 10 SDK (and the .NET 8 runtime to run the net8.0 build). Node.js:
`cd node && npm install && npm test` (Node 23.6+). Python: `cd python && pip install -e ".[test]" && pytest`.

## Contributing

Issues and pull requests are welcome; see [CONTRIBUTING.md](CONTRIBUTING.md). To report a
security problem, see [SECURITY.md](SECURITY.md).

## Licence

[MIT](LICENSE). Using the SDK needs a Render API account and API key; the service itself is
covered by the [Render API terms](https://renderapi.com/Landing/Terms).
