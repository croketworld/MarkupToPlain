using System;
using System.Collections.Generic;

namespace MarkupToPlain.GoogleWorkspace.Authentication;

/// <summary>Configures OAuth 2.0 user authentication options for Google Workspace.</summary>
public sealed class GoogleOAuthOptions
{
    /// <summary>Default read-only Drive scope.</summary>
    public const string DriveReadOnlyScope = "https://www.googleapis.com/auth/drive.readonly";

    /// <summary>Gets or sets the OAuth 2.0 client identifier (supplied via configuration or environment, never committed).</summary>
    public string ClientId { get; init; } = string.Empty;

    /// <summary>Gets or sets the requested OAuth scopes.</summary>
    public IReadOnlyList<string> Scopes { get; init; } = [DriveReadOnlyScope];

    /// <summary>Gets or sets the loopback redirect endpoint used for desktop authorization.</summary>
    public Uri RedirectEndpoint { get; init; } = new("http://127.0.0.1:49152/callback/");

    /// <summary>Gets or sets the Google OAuth authorization endpoint.</summary>
    public Uri AuthorizationEndpoint { get; init; } = new("https://accounts.google.com/o/oauth2/v2/auth");

    /// <summary>Gets or sets the Google OAuth token exchange endpoint.</summary>
    public Uri TokenEndpoint { get; init; } = new("https://oauth2.googleapis.com/token");

    /// <summary>Gets or sets the Google OAuth token revocation endpoint.</summary>
    public Uri RevocationEndpoint { get; init; } = new("https://oauth2.googleapis.com/revoke");

    /// <summary>Validates that OAuth configuration contains required non-empty client and endpoint settings.</summary>
    public void Validate()
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ClientId);
        ArgumentNullException.ThrowIfNull(Scopes);
        if (Scopes.Count == 0)
        {
            throw new ArgumentException("At least one OAuth scope must be specified.", nameof(Scopes));
        }

        ArgumentNullException.ThrowIfNull(RedirectEndpoint);
        ArgumentNullException.ThrowIfNull(AuthorizationEndpoint);
        ArgumentNullException.ThrowIfNull(TokenEndpoint);
        ArgumentNullException.ThrowIfNull(RevocationEndpoint);
    }
}
