# Contributing

Thanks for helping improve the Render API .NET SDK.

## Reporting a bug

Open an issue with:

- the `RenderApi.Client` version and .NET version;
- what you called, what you expected and what happened (exception and status code);
- a minimal template and JSON payload that reproduces it, if you can share one.

Never include your API key. For problems with your account, billing or a specific template on
the service, contact [support@renderapi.com](mailto:support@renderapi.com) instead.

## Pull requests

1. Open an issue first for anything bigger than a small fix, so we can agree the approach.
2. Add or update tests in `tests/RenderApi.Client.Tests`. They use a fake HTTP handler, so no
   network or API key is needed.
3. Run `dotnet test RenderApi.Sdk.slnx` before pushing.
4. Keep public API changes backward compatible; new options get safe defaults.

`src/RenderApi.Core` is shared with the Render API service, so changes to rendering or filter
behaviour there need extra care: they change what the service does too. We may ask to handle
those ourselves.

This repository is published from Render API's internal repository. When we accept a pull
request we merge it here and carry it into the next release; you'll be credited in the
changelog.

## Licence

By contributing, you agree that your contributions are licensed under the [MIT licence](LICENSE).
