# MarkupToPlain.GoogleWorkspace

Optional Google Workspace (OAuth 2.0 PKCE + Google Drive v3 export) integration for `MarkupToPlain`.

- Isolated from `MarkupToPlain.Core` and `MarkupToPlain.Formats` so local conversions work without Google dependencies.
- Uses minimal `drive.readonly` scopes by default.
- Never stores client secrets, access tokens, or refresh tokens in repositories or command-line logs.
