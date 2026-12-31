# Changelog

## Unreleased

- Console program: a PDF without any selectable text, such as a scanned one, now ends with exit code 1 and creates no file. It used to write an empty file and report success. `--loss-policy allow` keeps the old behaviour.

## 0.0.1

First public version: console program and library for .NET 11, with 42 formats, folders, batches, validation, loss reports, and Spanish and English texts.
