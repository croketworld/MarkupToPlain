# MarkupToPlain

**A flexible, extensible markup and document conversion library for .NET 11.**

MarkupToPlain provides a unified API to read, clean, inspect and convert structured text and document formats through a shared intermediate document model.

It is part of the `Crkw.Tools.Text` family of tools and is designed to work independently as a reusable .NET library.

## Features

- **Multi-format conversion:** convert documents between supported input and output formats.
- **Plain-text extraction:** extract readable text from markup and document files.
- **Structured conversion:** transform XML, HTML, JSON, YAML and other structured formats.
- **Intermediate document model:** process content independently of its original serialization format.
- **Information-loss diagnostics:** receive warnings when a conversion cannot preserve all source information.
- **Configurable output:** control indentation, text profiles, link targets, image alternatives and input limits.
- **OpenDocument support:** read ODT, ODS and ODP packages and generate basic OpenDocument outputs.
- **Office document support:** extract structured text from EPUB and OOXML packages.
- **Cross-platform:** built for modern .NET applications.

## Installation

Install the NuGet package:

```bash
dotnet add package MarkupToPlain.Formats
```

The package references `MarkupToPlain.Core` automatically.

## Quick start

```csharp
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Formats;

var converter = FormatCatalog.CreateDefaultEngine();

await using var input = File.OpenRead("document.html");

var result = await converter.ConvertAsync(
    input,
    "html",
    "json",
    cancellationToken: CancellationToken.None);

if (!result.Succeeded)
{
    foreach (var diagnostic in result.Diagnostics)
    {
        Console.Error.WriteLine(diagnostic.Message);
    }

    return;
}

Console.WriteLine(result.Content);
```

## Plain-text extraction

Convert markup into readable plain text:

```csharp
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Formats;

var converter = FormatCatalog.CreateDefaultEngine();

await using var input = File.OpenRead("article.md");

var result = await converter.ConvertAsync(
    input,
    "markdown",
    "txt",
    new ConversionOptions
    {
        TextProfile = "readable",
        IncludeLinkTargets = true,
        IncludeImageAlternatives = true
    });

if (result.Succeeded)
{
    Console.WriteLine(result.Content);
}
```

Available text profiles:

| Profile | Description |
|---|---|
| `readable` | Human-readable text with appropriate block separation. |
| `accessible` | Text designed to retain useful structural information. |
| `compact` | Reduced spacing and compact output. |
| `verbatim` | Maximum preservation of available text and line breaks. |

## Supported formats

The current implementation includes readers for:

- HTML
- XML
- JSON
- JSONC
- JSON Lines
- YAML
- TOML
- Markdown
- CSV
- TSV
- RTF
- INI
- Java Properties
- AsciiDoc subsets
- reStructuredText subsets
- Org mode subsets
- Textile subsets
- MediaWiki subsets
- BBCode subsets
- LaTeX text subsets
- Typst text subsets
- SRT subtitles
- WebVTT subtitles
- OpenDocument packages (ODT, ODS and ODP)
- EPUB packages
- OOXML packages (DOCX, XLSX and PPTX)

Available writers include:

- TXT
- HTML
- XML
- JSON
- YAML-compatible JSON
- TOML
- Markdown
- CSV
- TSV
- RTF
- ODT
- ODS
- ODP

**Important:** format availability does not imply full compliance with every feature of the corresponding standard. Some readers implement documented subsets, and some document-package readers currently focus on text extraction rather than complete document preservation.

See the implementation status and format coverage documentation for details.

## Conversion diagnostics

MarkupToPlain reports potential information loss during conversion.

You can configure the behaviour:

```csharp
var options = new ConversionOptions
{
    LossPolicy = LossPolicy.Warn
};
```

Available policies:

| Policy | Behaviour |
|---|---|
| `Fail` | Reject conversions when known information loss is detected. |
| `Warn` | Perform the conversion and return warnings. |
| `Allow` | Permit known information loss without warnings. |

Diagnostics are available through `ConversionResult.Diagnostics`.

## Architecture

MarkupToPlain separates document semantics from individual file formats.

Its main components are:

- **MarkupToPlain.Core:** conversion contracts, document model and conversion engine.
- **MarkupToPlain.Formats:** built-in readers, writers and format catalogue.
- **MarkupToPlain.GoogleWorkspace:** optional Google Drive integration.
- **MarkupToPlain.CLI:** command-line interface.

This architecture allows new format adapters to be introduced without coupling the core conversion engine to individual parsers.

## Requirements

- .NET 11
- Compatible .NET 11 SDK for development
- Windows or Linux for the current CLI implementation

## Project status

MarkupToPlain is under active development.

The implementation is being expanded towards broader standards coverage, improved document fidelity, additional serializers, configurable transformations and stronger conformance testing.

Consult the project documentation before relying on a particular format for production workloads.

## License

Distributed under the MIT License.

See the `LICENSE.txt` file for details.

## Part of Crkw.Tools.Text

MarkupToPlain belongs to the `Crkw.Tools.Text` ecosystem and is developed as an independent repository and solution, alongside AllToBraille.