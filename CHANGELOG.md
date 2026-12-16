# Changelog

## Unreleased

### Added
- Central .NET 11 build configuration (`global.json`, `Directory.Build.props`, `Directory.Packages.props`, `.editorconfig`) with `Nullable`, `AnalysisLevel=latest-all`, and `TreatWarningsAsErrors`.
- `MarkupToPlain.Core`: Intermediate document model (`Document`, blocks, inlines, `StructuredValue`), `DocumentConversionEngine`, `ConversionPlanner`, `FormatRegistry`, `FormatDetector`, `LossPolicy`/`LossReport`, `PlainTextWriter` (`readable`, `accessible`, `compact`, `verbatim`), typed transformation pipeline (`ITransformation`), and `LegacyTextCleanerAdapter`.
- `MarkupToPlain.Formats`: Readers, writers, and validators for HTML5/XHTML, XML (DTD blocked), SVG, MathML, DocBook/DITA/JATS/TEI/OPML, JSON/JSONL/JSONC, YAML, CSV/TSV, TOML, INI, Properties, Markdown/GFM, RTF, AsciiDoc, reStructuredText, Org, Textile, MediaWiki, BBCode, LaTeX, Typst, MDX, SRT, WebVTT, `SafePackageReader`, OpenDocument (`odt`, `ods`, `odp`, `odg`), EPUB, OOXML (`docx`, `xlsx`, `pptx`), and textual PDF.
- `MarkupToPlain.GoogleWorkspace`: Isolated OAuth 2.0 PKCE flow, `GoogleCredentialStore`, paginated `GoogleDriveClient`, export mapper, and `GoogleDocumentConversionService`.
- `MarkupToPlain.CLI`: Subcommands (`convert`, `clean`, `inspect`, `validate`, `formats`, `batch`, `auth google`), stdin/stdout support, include/exclude globs, dry-run, JSON reports, atomic file writes, and bilingual `.resx` (`es-ES` / `en-GB`).
- Twin xUnit test suites across all four projects (`MarkupToPlain.Core.Tests`, `MarkupToPlain.Formats.Tests`, `MarkupToPlain.GoogleWorkspace.Tests`, `MarkupToPlain.CLI.Tests`).
