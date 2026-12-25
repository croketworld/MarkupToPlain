# Architecture Overview

MarkupToPlain follows a strict layered architecture across three independent projects:

1. **`MarkupToPlain.Core`**:
   - Format-independent Intermediate Representation (`Document`, `BlockNode`, `InlineNode`, `StructuredValue`).
   - Registry, format detection, planning, options, diagnostics (`MTP0001`–`MTP0015`), loss model (`LossPolicy`, `LossReport`), `PlainTextWriter`, typed `ITransformation` pipeline, and legacy `ITextCleaner` compatibility adapter.
   - Zero third-party parser dependencies.
2. **`MarkupToPlain.Formats`**:
   - Concrete `IFormatReader`, `IFormatWriter`, and `IFormatValidator` implementations using verified .NET 11 libraries (`AngleSharp`, `Markdig`, `YamlDotNet`, `Tomlyn`, `PdfPig`) plus `SafePackageReader` for ZIP-based formats.
   - `FormatCatalog.CreateDefaultRegistry()` & `FormatCatalog.CreateDefaultEngine()`.
3. **`MarkupToPlain.CLI`**:
   - Thin executable entrypoint delegating argument parsing, batch manifests, atomic I/O, and localization (`.resx` `es-ES` / `en-GB`) to `CommandDispatcher`.
