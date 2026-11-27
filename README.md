# Render API .NET SDK

The official .NET client for [Render API](https://renderapi.com): render PDF, text/email and
true/false decision templates from JSON.

```bash
dotnet add package RenderApi.Client
```

- **Text and boolean templates render locally** from a cached copy of the template: no network
  call per render, and local renders don't count towards your plan.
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

The filter expression engine here is the same code the service uses, so a filter behaves
identically whether a template renders locally or through the API. The syntax is documented in
the [filter expression reference](https://renderapi.com/guides/filter-expressions).

## Building

```bash
dotnet test RenderApi.Sdk.slnx
```

Needs the .NET 10 SDK (and the .NET 8 runtime to run the net8.0 build).

## Contributing

Issues and pull requests are welcome; see [CONTRIBUTING.md](CONTRIBUTING.md). To report a
security problem, see [SECURITY.md](SECURITY.md).

## Licence

[MIT](LICENSE). Using the SDK needs a Render API account and API key; the service itself is
covered by the [Render API terms](https://renderapi.com/Landing/Terms).
