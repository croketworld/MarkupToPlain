# MarkupToPlain.CLI

Command-line tool to convert, clean, inspect, and validate markup, structured data, and packaged documents on .NET 11.

```bash
dotnet run --project MarkupToPlain.CLI -- convert document.html --to markdown --output out.md
dotnet run --project MarkupToPlain.CLI -- clean ./documents --output ./text --profile readable
dotnet run --project MarkupToPlain.CLI -- inspect document.odt --json
dotnet run --project MarkupToPlain.CLI -- validate file.xml
dotnet run --project MarkupToPlain.CLI -- formats
dotnet run --project MarkupToPlain.CLI -- batch manifest.json
dotnet run --project MarkupToPlain.CLI -- auth google status
```

Backward-compatible invocation:

```bash
dotnet run --project MarkupToPlain.CLI -- document.html --output ./text --silent
```

Key options: `--from`, `--to`, `--output`, `--profile`, `--loss-policy` (`allow|warn|fail`), `--encoding`, `--include`, `--exclude`, `--format-options`, `--overwrite`, `--dry-run`, `--json`, `--silent`, `--help`.
