# Format Support Matrix

This table distinguishes between `Stable` full parsers/serializers and `Partial` subset or text-extraction adapters as declared by each `FormatDescriptor`.

| Format ID | Display Name | Status | Capabilities | Standard / Scope |
|---|---|---|---|---|
| `txt` | Plain Text | Stable | Write, Clean | RFC 5147 (`readable`, `accessible`, `compact`, `verbatim` profiles) |
| `html` | HTML5 | Stable | Read, Write, Clean | WHATWG HTML via AngleSharp (`IsScripting = false`) |
| `xhtml` | XHTML | Stable | Read, Clean | XHTML 1.x / HTML5 XML without scripting |
| `xml` | XML 1.0 | Stable | Read, Write, Validate, Clean | W3C XML 1.0; XML to XML keeps namespaces, attributes and mixed content (`DtdProcessing.Prohibit`, `XmlResolver = null`) |
| `json` | JSON | Stable | Read, Write, Validate, Clean | RFC 8259 (`System.Text.Json`) |
| `jsonl` | JSON Lines / NDJSON | Stable | Read, Write, Clean | Line-delimited JSON |
| `jsonc` | JSON with Comments | Partial | Read, Clean | JSONC (`JsonCommentHandling.Skip`) |
| `yaml` | YAML 1.2 | Stable | Read, Write, Clean | YAML 1.2 via YamlDotNet with depth/alias expansion limits |
| `csv` / `tsv` | Delimited Text | Stable | Read, Write, Clean | RFC 4180. In CSV the separator (`,` `;` tab `\|`) and a `sep=` line are detected; `delimiter` and `output-delimiter` set it by hand |
| `toml` | TOML | Stable | Read, Write, Clean | TOML 1.0 via Tomlyn (`TomlSerializer`) |
| `markdown` | Markdown | Stable | Read, Write, Clean | CommonMark + GFM tables/task lists/footnotes via Markdig |
| `ini` / `properties` | Configuration | Partial | Read, Write, Clean | INI sections & Java `.properties` (`\uXXXX` unescaping) |
| `rtf` | Rich Text Format | Partial | Read, Write, Clean | Stateful group/destination parser & `\uN` decoder |
| `svg` / `mathml` | Vector & Math XML | Partial | Read, Clean | SVG titles/desc/text; MathML expression preservation |
| `docbook` / `dita` / `jats` / `tei` / `opml` | XML Vocabularies | Partial | Read, Clean | Semantic subsets layered over `XmlFormatReader` |
| `asciidoc` / `rst` | Technical Markup | Partial | Read, Write, Clean | Declared semantic subsets; `include::` / raw directives ignored |
| `org` / `textile` / `mediawiki` / `bbcode` | Extended Markup | Partial | Read, Clean | Declared semantic subsets |
| `latex` / `typst` / `mdx` | Authoring Languages | Partial | Read, Clean | Text/math/code subsets; imports/scripts ignored |
| `srt` / `webvtt` | Subtitles | Partial | Read, Clean | Cue timestamps and text preserved |
| `odt` / `ods` / `odp` | OpenDocument | Partial | Read, Write, Clean | ODF 1.4/1.3/1.2 text, sheets, slides, notes via `SafePackageReader` |
| `odg` | OpenDocument Drawing | Partial | Read, Clean | Text shapes and descriptions; vector geometry omitted |
| `epub` | EPUB 2 / 3 | Partial | Read, Clean | Container, OPF spine, XHTML chapters without scripts |
| `docx` / `xlsx` / `pptx` | OOXML Office | Partial | Read, Clean | Structural body, sheets, slides, notes; VBA macros stripped |
| `pdf` | PDF (Textual Adapter) | Partial | Read, Clean | Selectable text through PdfPig, with columns, headings and lists; flags scanned PDFs; JS ignored |
