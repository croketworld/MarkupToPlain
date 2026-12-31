# Changelog

## Unreleased

- Console program: a PDF without any selectable text, such as a scanned one, now ends with exit code 1 and creates no file. It used to write an empty file and report success. `--loss-policy allow` keeps the old behaviour.
- A damaged DOCX, XLSX, PPTX, EPUB or OpenDocument file no longer closes the program: it is reported and the other files are converted. The same happens with a file that cannot be opened.
- The console says when a table, a hidden sheet or slide, the speaker notes or a formula without a saved value is not in the result. `--loss-policy allow` turns it off.
- `--to` also accepts an extension, such as `md`.

## 0.0.1

First public version: console program and library for .NET 11, with 42 formats, folders, batches, validation, loss reports, and Spanish and English texts.
