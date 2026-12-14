# MarkupToPlain.CLI

Converts marked-up documents into clean text. Initial formats: HTML, XML, JSON, Markdown, CSV/TSV, YAML and RTF.

```bash
dotnet run --project src/MarkupToPlain.CLI -- document.html
dotnet run --project src/MarkupToPlain.CLI -- ./documents --output ./text
dotnet run --project src/MarkupToPlain.CLI -- --help
```

Options: `--output DIR`, `--silent`, `--help`. With no arguments, an interactive menu is shown. Reusable logic lives in `MarkupToPlain.Core`.

