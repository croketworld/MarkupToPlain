# Information Loss Matrix & Policies

MarkupToPlain uses `LossReport` and `LossPolicy` (`Fail`, `Warn`, `Allow`) so semantic or structural loss is never hidden silently.

## Common Loss Scenarios

| Route / Feature | Loss Item Feature | Behavior |
|---|---|---|
| Rich markup -> `txt` | `InlineEmphasis`, `Tables`, `Images` | Emphasis/strong markers stripped; tables linearized; image alt texts optionally omitted |
| HTML / EPUB with `<script>` | `Scripts` (`MTP0013`) | Script tags stripped; never executed |
| ODS / XLSX with formulas | `Formulas` | Formula expressions preserved in attributes (`formula`); never recalculated |
| XLSX with formulas whose value is not saved | `FormulasWithoutValue` | The cell is left blank |
| ODP / PPTX with speaker notes | `SpeakerNotes` | Omitted unless `ConversionOptions.IncludeHiddenContent = true` |
| ODF / OOXML with VBA/Basic macros | `Macros` (`MTP0013`) | Macro entries ignored cleanly |
| ODG drawing | `VectorGeometry` | Shape text extracted; coordinates and vector paths omitted |
| Scanned / image-only PDF | `ScannedOrNonSelectablePdf` | Reported via `LossReport` + warning diagnostic; OCR remains external. The console program fails with exit code 1 and writes nothing when no page has text, unless the policy is `allow` |
| MDX with ESM imports/exports | `MdxExpressions` (`MTP0013`) | `import`/`export` lines stripped; JS/JSX never executed |
| XML -> documents or other data formats | `XmlNamespaces`, `MixedContent`, `XmlAttributes` | Text kept; prefixes, the order of text and elements, and the difference between attribute and element are lost |
| Document with several tables -> `csv` / `tsv` | `OutsideFirstTable` | Only the first table is written |
