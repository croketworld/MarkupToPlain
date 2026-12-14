# MarkupToPlain.CLI

Convierte documentos marcados a texto limpio. Formatos iniciales: HTML, XML, JSON, Markdown, CSV/TSV, YAML y RTF.

```bash
dotnet run --project src/MarkupToPlain.CLI -- documento.html
dotnet run --project src/MarkupToPlain.CLI -- ./documentos --output ./texto
dotnet run --project src/MarkupToPlain.CLI -- --help
```

Opciones: `--output DIR`, `--silent`, `--help`. Sin argumentos muestra un menú interactivo. La lógica reutilizable reside en `MarkupToPlain.Core`.

