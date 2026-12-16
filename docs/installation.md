# Installation & Building / Instalación y Compilación

## Prerequisites

- .NET 11 SDK (`11.0.100` or compatible per `global.json`)
- Supported platforms: Linux and Windows

## Build & Test from Source

```bash
dotnet restore
dotnet build --configuration Release
dotnet test --configuration Release --no-build
```

## Library Usage via Project or Package References

- `MarkupToPlain.Core`: Intermediate document model (`Document`), conversion contracts, `DocumentConversionEngine`, `PlainTextWriter`, and typed transformations (`ITransformation`).
- `MarkupToPlain.Formats`: Built-in readers, writers, validators, `SafePackageReader`, and `FormatCatalog.CreateDefaultEngine()`.
- `MarkupToPlain.GoogleWorkspace`: Optional OAuth 2.0 PKCE authentication and Google Drive v3 export adapter.
- `MarkupToPlain.CLI`: Executable console interface (`MarkupToPlain`).
