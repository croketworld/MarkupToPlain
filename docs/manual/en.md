---
title: MarkupToPlain
subtitle: User manual · version 0.0.1
lang: en-GB
---

# What it does

MarkupToPlain takes the text out of your documents and converts them from one format to another: Markdown, HTML, Word, EPUB, PDF, CSV and many more. You use it from the console, on Windows and Linux. It never changes the original document.

# Install

You need [Git](https://git-scm.com/downloads) and the [.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0). Open a console and type:

```
git clone https://github.com/croketworld/MarkupToPlain.git
cd MarkupToPlain
dotnet publish MarkupToPlain.CLI --configuration Release --output published
```

The program is in the `published` folder. Go into it with `cd published`. In the examples of this manual, type `.\MarkupToPlain` on Windows or `./MarkupToPlain` on Linux.

To check it, ask for the help: `MarkupToPlain --help`.

# Get the text

![Console with a document cleaned, converted and inspected](../images/console-en.png)

| I want… | I type… |
| --- | --- |
| The text of a document | `MarkupToPlain clean report.docx` |
| To see it on the screen, without saving it | `MarkupToPlain clean report.docx --output -` |
| To choose where it is saved | `MarkupToPlain clean report.docx --output text.txt` |
| The text of a whole folder | `MarkupToPlain clean documents --output text` |
| Only some files | `MarkupToPlain clean documents --output text --include "*.md"` |
| To see what it would do, without writing anything | I add `--dry-run` |

If you do not say where, the text is saved next to the document, with the same name and the `.txt` extension.

## How the text looks

Add `--profile` and one of these names:

| Profile | What it is for |
| --- | --- |
| `readable` | Comfortable reading. It is the one used if you do not choose another |
| `accessible` | Screen readers: it marks the headings, for example `[H1] Report` |
| `compact` | Taking up little space, to search or index |
| `verbatim` | Keeping as much of the text and its line breaks as possible |

# Convert to another format

Turn a document into HTML:

```text
MarkupToPlain convert report.md --to html --output report.html
```

Change the separator of a CSV:

```text
MarkupToPlain convert data.csv --to csv --format-options "output-delimiter=tab" --output -
```

Convert only one sheet of a workbook:

```text
MarkupToPlain convert book.xlsx --to csv --format-options "sheet=Summary" --output sheet.csv
```

See which formats there are:

```text
MarkupToPlain formats
```

In the list of formats, `Read` means that it reads it, `Write` that it writes it and `Partial` that it only supports a part.

Some formats cannot keep everything. A CSV, for example, only keeps the first table. With `--loss-policy fail`, the program does not convert if something would be lost. Without that option, it tells you what is left out.

# Check a document

| I want… | I type… |
| --- | --- |
| To know its format and size | `MarkupToPlain inspect report.md` |
| To check whether it is valid | `MarkupToPlain validate data.xml` |

# Do several conversions at once

Write the list in a file, for example `list.json`:

```
{
  "version": "1.0",
  "items": [
    { "input": "report.md", "to": "html", "output": "report.html" },
    { "input": "data.csv", "to": "json", "output": "data.json" }
  ]
}
```

Then type `MarkupToPlain batch list.json`.

# If something goes wrong

| What happens | What you can do |
| --- | --- |
| The output file already exists | Choose another name, or add `--overwrite` to replace it. |
| The input is not found | Check the name and the folder. If it has spaces, put it in quotes. |
| There is no writer for the format | That format cannot be written. See `MarkupToPlain formats`. |
| The conversion was rejected | Some content was going to be lost. Remove `--loss-policy fail` if you accept it. |
| A PDF gives no text | It is scanned: it contains pictures, not text. |
| The messages are in another language | Add `--lang en-GB`. |
| Something else | Tell us on [GitHub](https://github.com/croketworld/MarkupToPlain/issues). |

To use it in a script: it exits with 0 if all goes well, with 1 if it cannot read or write, with 2 if the document is not valid or content would be lost, and with 64 if the command is wrong.

# Uninstall

Delete the `MarkupToPlain` folder. It installs nothing outside it.
