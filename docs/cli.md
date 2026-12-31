# CLI Reference

Executable name: `MarkupToPlain`

## Subcommands

| Command | Purpose |
|---|---|
| `convert [inputs...] --to <fmt>` | Convert files, recursive directories, or stdin (`-`) into any registered target format |
| `clean [inputs...]` | Extract deterministic plain text (`--to txt` by default) |
| `inspect <file\|->` | Print detected format, confidence, metadata, and AST metrics |
| `validate <file\|->` | Validate syntax, DTD blocking, and configured limits |
| `formats` | List registered formats, maturity (`Stable`/`Partial`), capabilities, and extensions |
| `batch <manifest.json>` | Validate and run a versioned batch manifest with bounded concurrency |

## Options

- `--from <format>` / `--to <format>`: Explicit source/target format identifiers. The target can also be an extension, such as `md`
- `--output <file|dir|->` (`-o`): Target file, directory, or `-` for stdout
- `--profile <readable|accessible|compact|verbatim>`: Plain-text output profile
- `--loss-policy <allow|warn|fail>`: Information-loss policy
- `--format-options <name=value;name=value>`: Options of one format:
  - `sheet=Summary`: the only sheet to read from XLSX or ODS
  - `delimiter=;`: the separator of the columns in CSV, to read and to write. A character, or `comma`, `semicolon`, `tab` or `pipe`
  - `output-delimiter=tab`: a different separator for the file that is written
- `--encoding <name>`: Default encoding (e.g. `utf-8`)
- `--include <glob>` / `--exclude <glob>`: Filename/relative-path filters for directory traversal
- `--overwrite` / `--dry-run` / `--json` / `--silent` / `--help`

## Exit Codes

- `0`: Operation completed successfully
- `1`: I/O or unexpected runtime failure, or a PDF without any selectable text (nothing is written, unless `--loss-policy allow`)
- `2`: Validation failure, unsafe content rejected, or loss policy `Fail` triggered
- `64`: Invalid CLI arguments or usage error

## Batch manifest

```json
{
  "version": "1.0",
  "items": [
    { "input": "report.md", "to": "html", "output": "report.html" }
  ]
}
```
