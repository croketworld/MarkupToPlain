# Security & Threat Model

MarkupToPlain treats every input document as untrusted.

## Implemented Controls

1. **XXE / DTD Mitigation (`MTP0012`)**:
   - All XML parsers (`XmlFormatReader`, XML vocabularies, ODF, OOXML, EPUB OPF/container) configure `DtdProcessing.Prohibit`, `XmlResolver = null`, and bounded entity/character counts.
2. **Archive & Zip-Bomb Defense (`MTP0014`)**:
   - `SafePackageReader` reads archives in memory without disk extraction, rejecting absolute paths, drive prefixes, `..` traversal (Zip Slip), duplicate entries, entry counts > `MaxEntries`, entry sizes > `MaxEntryUncompressedBytes`, total size > `MaxTotalUncompressedBytes`, and compression ratios > `MaxCompressionRatio`.
3. **No Active Content Execution (`MTP0013`)**:
   - HTML/XHTML (`IsScripting = false`, external fetching off), ODF `Basic/`/`Scripts/`, OOXML `vbaProject.bin`, MDX `import`/`export`/JSX, LaTeX `\input`/`\include`, AsciiDoc `include::`, reST `.. include::`/`.. raw::`, and PDF `/JavaScript` are ignored cleanly without execution.
4. **Resource Exhaustion Bounds (`MTP0004`–`MTP0007`)**:
   - Bounded stream reads (`MaxInputBytes`), AST depth (`MaxDepth`), total node limits (`MaxNodes`), YAML alias expansion caps, and linked cancellation timeouts (`Timeout`).
5. **Credential Hygiene**:
   - OAuth 2.0 tokens are restricted to user-local storage (`0600` on Unix) and never logged or committed.
