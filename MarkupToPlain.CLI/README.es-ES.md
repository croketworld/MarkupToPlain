# MarkupToPlain.CLI

Herramienta de línea de comandos para convertir, limpiar, inspeccionar y validar documentos marcados y empaquetados en .NET 11.

```bash
dotnet run --project MarkupToPlain.CLI -- convert documento.html --to markdown --output salida.md
dotnet run --project MarkupToPlain.CLI -- clean ./documentos --output ./texto --profile readable
dotnet run --project MarkupToPlain.CLI -- inspect documento.odt --json
dotnet run --project MarkupToPlain.CLI -- validate archivo.xml
dotnet run --project MarkupToPlain.CLI -- formats
dotnet run --project MarkupToPlain.CLI -- batch manifiesto.json
dotnet run --project MarkupToPlain.CLI -- auth google status
```

Uso heredado compatible:

```bash
dotnet run --project MarkupToPlain.CLI -- documento.html --output ./texto --silent
```

Opciones principales: `--from`, `--to`, `--output`, `--profile`, `--loss-policy` (`allow|warn|fail`), `--encoding`, `--include`, `--exclude`, `--format-options`, `--overwrite`, `--dry-run`, `--json`, `--silent`, `--help`.
