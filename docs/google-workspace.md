# Google Workspace Integration

`MarkupToPlain.GoogleWorkspace` is an optional package isolated from `MarkupToPlain.Core` and `MarkupToPlain.Formats`.

## Capabilities

- **OAuth 2.0 PKCE Authorization** (`GoogleAuthorizationService`):
  - Read-only default scope: `https://www.googleapis.com/auth/drive.readonly`.
  - Tokens stored locally via `IGoogleCredentialStore` (`GoogleCredentialStore`) in OS user-local app data (`0600` on Linux/macOS), never in repositories or CLI output.
- **Google Drive Export & Download** (`GoogleDriveClient`, `GoogleExportService`):
  - Queries `about?fields=exportFormats` and maps native Workspace documents (`application/vnd.google-apps.document`, `spreadsheet`, `presentation`, `drawing`) to compatible local formats (`odt`/`docx`, `ods`/`xlsx`, `odp`/`pptx`, `svg`).
  - Downloads binary files using `alt=media` and exports Workspace documents bounded by `DefaultMaxExportBytes` (10 MiB default) with transient HTTP retries and `CancellationToken`.
- **Pipeline Bridge** (`GoogleDocumentConversionService`):
  - Feeds exported streams straight into `DocumentConversionEngine`.

## CLI Usage

```bash
export MARKUPTOPLAIN_GOOGLE_CLIENT_ID="your-oauth-client-id"
MarkupToPlain auth google login
MarkupToPlain auth google status
MarkupToPlain auth google logout
```
