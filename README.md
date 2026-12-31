<h1 align="center">MarkupToPlain</h1>

<p align="center"><b><a href="#es">Español</a> · <a href="#en">English</a></b></p>

---

<a id="es"></a>

## Español

MarkupToPlain extrae texto de documentos y los convierte de un formato a otro: Markdown, HTML, JSON, CSV, Word, EPUB, OpenDocument y muchos más. Incluye un programa de consola y una biblioteca para .NET 11.

Sirve para limpiar documentos antes de buscarlos, indexarlos o leerlos con un lector de pantalla, y para convertir carpetas enteras sin abrir los archivos uno a uno.

![Consola con un documento Markdown limpiado, convertido a HTML e inspeccionado](docs/images/consola-es.png)

**Manual de usuario en PDF:** [español](docs/MarkupToPlain-manual-es.pdf) · [inglés](docs/MarkupToPlain-manual-en.pdf)

[Ejemplo](#es-ejemplo) · [Funciones](#es-funciones) · [Formatos](#es-formatos) · [Instalación](#es-instalacion) · [Uso](#es-uso) · [Biblioteca](#es-biblioteca) · [Pruebas](#es-pruebas) · [Estado](#es-estado) · [Licencia](#es-licencia)

<a id="es-ejemplo"></a>

### Ejemplo

Con este archivo, `nota.md`:

```markdown
# Lista de la compra

- [x] Pan
- [ ] **Leche**

| Producto | Precio |
| --- | --- |
| Pan | 1,20 |

Ver [tienda](https://example.com).
```

Esta es la salida real de `MarkupToPlain clean nota.md --output -`:

```text
Lista de la compra

- [x] Pan
- [ ] Leche

Producto Precio
Pan 1,20

Ver tienda (https://example.com).
```

<a id="es-funciones"></a>

### Funciones

- **Extrae texto** con cuatro perfiles: legible, accesible, compacto y literal.
- **Convierte entre formatos** un archivo, una carpeta o lo que llegue por la entrada estándar.
- **Avisa de lo que se pierde** cuando el formato de destino no puede guardar todo el contenido.
- **Trabaja por lotes** con un manifiesto JSON.
- **Reconoce el separador de los CSV,** también con punto y coma, y deja elegir otro.
- **Inspecciona y valida** documentos.
- **Se protege de archivos peligrosos:** limita el tamaño y la profundidad, y rechaza archivos comprimidos manipulados.
- **Está en español e inglés.**

<a id="es-formatos"></a>

### Formatos

| Uso | Estables | Parciales |
| --- | --- | --- |
| Leer y escribir | Markdown, HTML, XML, JSON, JSON Lines, YAML, TOML, CSV, TSV | AsciiDoc, reStructuredText, RTF, INI, Java Properties, ODT, ODS, ODP |
| Solo leer | XHTML | DOCX, XLSX, PPTX, EPUB, PDF, ODG, LaTeX, Typst, MediaWiki, Textile, BBCode, Org, MDX, SRT, WebVTT, SVG, MathML, DITA, DocBook, JATS, TEI, OPML, JSONC |
| Solo escribir | Texto plano | |

«Parcial» significa que se lee o escribe una parte del formato, sobre todo el texto y la estructura básica. `MarkupToPlain formats` muestra la lista completa.

<a id="es-instalacion"></a>

### Requisitos e instalación

Necesitas el [SDK de .NET 11](https://dotnet.microsoft.com/download). Todavía no hay descargas ni paquetes en NuGet: se compila desde el código.

```bash
git clone https://github.com/croketworld/MarkupToPlain.git
cd MarkupToPlain
dotnet publish MarkupToPlain.CLI --configuration Release --output publicado
```

El programa queda en la carpeta `publicado`, con el nombre `MarkupToPlain`.

<a id="es-uso"></a>

### Uso

```bash
# Extraer el texto de una carpeta
MarkupToPlain clean ./documentos --output ./texto --profile readable

# Convertir un archivo
MarkupToPlain convert informe.md --to html --output informe.html

# Ver el formato y las medidas de un documento
MarkupToPlain inspect informe.md

# Comprobar si un documento es válido
MarkupToPlain validate datos.xml
```

| Opción | Para qué sirve |
| --- | --- |
| `--from`, `--to` | Formato de origen y de destino |
| `--output` | Archivo o carpeta de salida. Con `-`, muestra el resultado en pantalla |
| `--profile` | `readable`, `accessible`, `compact` o `verbatim` |
| `--loss-policy` | Qué hacer si se pierde contenido: `allow`, `warn` o `fail` |
| `--include`, `--exclude` | Elegir archivos de una carpeta |
| `--format-options` | Separador de un CSV (`delimiter=tab`) u hoja de un libro (`sheet=Resumen`) |
| `--dry-run` | Mostrar lo que haría, sin escribir |
| `--overwrite` | Reemplazar archivos existentes |
| `--lang` | `es-ES` o `en-GB` |

Si en una carpeta hay dos archivos con el mismo nombre, como `informe.docx` e `informe.pdf`, se guardan los dos: `informe.docx.txt` e `informe.pdf.txt`.

`MarkupToPlain --help` muestra el resto. La [guía de la consola](docs/cli.md) explica cada orden y el manifiesto de los lotes (en inglés).

<a id="es-biblioteca"></a>

### Usarla como biblioteca

Añade una referencia al proyecto `MarkupToPlain.Formats`:

```csharp
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Formats;

var motor = FormatCatalog.CreateDefaultEngine();
await using var entrada = File.OpenRead("articulo.md");

var resultado = await motor.ConvertAsync(entrada, "markdown", "txt",
    new ConversionOptions { LossPolicy = LossPolicy.Warn });

if (resultado.Succeeded)
    Console.WriteLine(resultado.Content);
```

`resultado.Diagnostics` contiene los avisos y errores.

<a id="es-pruebas"></a>

### Compilar y probar

```bash
dotnet build --configuration Release
dotnet test --configuration Release
```

| Carpeta | Contenido |
| --- | --- |
| `MarkupToPlain.Core` | Modelo de documento, motor de conversión y texto plano |
| `MarkupToPlain.Formats` | Lectores y escritores de cada formato |
| `MarkupToPlain.CLI` | Programa de consola |
| `docs` | Guías de uso, formatos y seguridad |
| `tests` | Pruebas |

<a id="es-estado"></a>

### Estado y límites

Versión 0.0.1. Las pruebas automáticas pasan en Windows y en Ubuntu.

- La lectura de PDF y de documentos de Office saca texto: no conserva el diseño ni las imágenes.
- De un PDF escaneado no se obtiene texto, porque no hay reconocimiento de caracteres. La consola lo avisa, termina con 1 y no crea ningún archivo.
- Las macros y los scripts de los documentos nunca se ejecutan ni se copian.
- CSV y TSV solo guardan la primera tabla del documento.

<a id="es-licencia"></a>

### Créditos y licencia

Creado por [CroketWorld](https://croket.tech). Usa [Markdig](https://github.com/xoofx/markdig), [AngleSharp](https://github.com/AngleSharp/AngleSharp), [Tomlyn](https://github.com/xoofx/Tomlyn), [YamlDotNet](https://github.com/aaubry/YamlDotNet) y [PdfPig](https://github.com/UglyToad/PdfPig). Sus licencias están en [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).

Licencia MIT: consulta [LICENSE.txt](LICENSE.txt). Para colaborar, lee [CONTRIBUTING.md](CONTRIBUTING.md).

---

<a id="en"></a>

## English

MarkupToPlain extracts text from documents and converts them from one format to another: Markdown, HTML, JSON, CSV, Word, EPUB, OpenDocument and many more. It includes a console program and a library for .NET 11.

Use it to clean up documents before searching, indexing or reading them with a screen reader, and to convert whole folders without opening the files one by one.

![Console with a Markdown document cleaned, converted to HTML and inspected](docs/images/console-en.png)

**User manual in PDF:** [English](docs/MarkupToPlain-manual-en.pdf) · [Spanish](docs/MarkupToPlain-manual-es.pdf)

[Example](#en-example) · [Features](#en-features) · [Formats](#en-formats) · [Installation](#en-installation) · [Usage](#en-usage) · [Library](#en-library) · [Testing](#en-testing) · [Status](#en-status) · [Licence](#en-licence)

<a id="en-example"></a>

### Example

With this file, `nota.md`:

```markdown
# Lista de la compra

- [x] Pan
- [ ] **Leche**

| Producto | Precio |
| --- | --- |
| Pan | 1,20 |

Ver [tienda](https://example.com).
```

This is the real output of `MarkupToPlain clean nota.md --output -`:

```text
Lista de la compra

- [x] Pan
- [ ] Leche

Producto Precio
Pan 1,20

Ver tienda (https://example.com).
```

<a id="en-features"></a>

### Features

- **Extracts text** with four profiles: readable, accessible, compact and verbatim.
- **Converts between formats** a file, a folder or whatever arrives through standard input.
- **Warns about what is lost** when the target format cannot hold all the content.
- **Works in batches** with a JSON manifest.
- **Recognises the separator of CSV files,** semicolons included, and lets you choose another.
- **Inspects and validates** documents.
- **Guards against dangerous files:** it limits size and depth, and rejects tampered archives.
- **Is available in Spanish and English.**

<a id="en-formats"></a>

### Formats

| Use | Stable | Partial |
| --- | --- | --- |
| Read and write | Markdown, HTML, XML, JSON, JSON Lines, YAML, TOML, CSV, TSV | AsciiDoc, reStructuredText, RTF, INI, Java Properties, ODT, ODS, ODP |
| Read only | XHTML | DOCX, XLSX, PPTX, EPUB, PDF, ODG, LaTeX, Typst, MediaWiki, Textile, BBCode, Org, MDX, SRT, WebVTT, SVG, MathML, DITA, DocBook, JATS, TEI, OPML, JSONC |
| Write only | Plain text | |

"Partial" means that part of the format is read or written, mainly the text and basic structure. `MarkupToPlain formats` shows the full list.

<a id="en-installation"></a>

### Requirements and installation

You need the [.NET 11 SDK](https://dotnet.microsoft.com/download). There are no downloads or NuGet packages yet: you build it from the source code.

```bash
git clone https://github.com/croketworld/MarkupToPlain.git
cd MarkupToPlain
dotnet publish MarkupToPlain.CLI --configuration Release --output published
```

The program is written to the `published` folder and is called `MarkupToPlain`.

<a id="en-usage"></a>

### Usage

```bash
# Extract the text from a folder
MarkupToPlain clean ./documents --output ./text --profile readable

# Convert a file
MarkupToPlain convert report.md --to html --output report.html

# See a document's format and measurements
MarkupToPlain inspect report.md

# Check whether a document is valid
MarkupToPlain validate data.xml
```

| Option | What it is for |
| --- | --- |
| `--from`, `--to` | Source and target format |
| `--output` | Output file or folder. With `-`, it shows the result on screen |
| `--profile` | `readable`, `accessible`, `compact` or `verbatim` |
| `--loss-policy` | What to do if content is lost: `allow`, `warn` or `fail` |
| `--include`, `--exclude` | Choose files from a folder |
| `--format-options` | Separator of a CSV (`delimiter=tab`) or sheet of a workbook (`sheet=Summary`) |
| `--dry-run` | Show what it would do, without writing |
| `--overwrite` | Replace existing files |
| `--lang` | `es-ES` or `en-GB` |

If a folder has two files with the same name, such as `report.docx` and `report.pdf`, both are kept: `report.docx.txt` and `report.pdf.txt`.

`MarkupToPlain --help` shows the rest. The [console guide](docs/cli.md) explains each command and the batch manifest.

<a id="en-library"></a>

### Using it as a library

Add a reference to the `MarkupToPlain.Formats` project:

```csharp
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Formats;

var engine = FormatCatalog.CreateDefaultEngine();
await using var input = File.OpenRead("article.md");

var result = await engine.ConvertAsync(input, "markdown", "txt",
    new ConversionOptions { LossPolicy = LossPolicy.Warn });

if (result.Succeeded)
    Console.WriteLine(result.Content);
```

`result.Diagnostics` contains the warnings and errors.

<a id="en-testing"></a>

### Building and testing

```bash
dotnet build --configuration Release
dotnet test --configuration Release
```

| Folder | Contents |
| --- | --- |
| `MarkupToPlain.Core` | Document model, conversion engine and plain text |
| `MarkupToPlain.Formats` | Readers and writers for each format |
| `MarkupToPlain.CLI` | Console program |
| `docs` | Usage, format and security guides |
| `tests` | Tests |

<a id="en-status"></a>

### Status and limitations

Version 0.0.1. The automated tests pass on Windows and Ubuntu.

- Reading PDF and Office documents extracts text: it does not keep the layout or the images.
- No text comes out of a scanned PDF, because there is no character recognition. The console program says so, exits with 1 and creates no file.
- Macros and scripts inside documents are never run or copied.
- CSV and TSV only keep the first table of the document.

<a id="en-licence"></a>

### Credits and licence

Created by [CroketWorld](https://croket.tech). It uses [Markdig](https://github.com/xoofx/markdig), [AngleSharp](https://github.com/AngleSharp/AngleSharp), [Tomlyn](https://github.com/xoofx/Tomlyn), [YamlDotNet](https://github.com/aaubry/YamlDotNet) and [PdfPig](https://github.com/UglyToad/PdfPig). Their licences are in [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).

MIT licence: see [LICENSE.txt](LICENSE.txt). To contribute, read [CONTRIBUTING.md](CONTRIBUTING.md).
