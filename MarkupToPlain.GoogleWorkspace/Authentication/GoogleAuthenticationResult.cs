using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace MarkupToPlain.GoogleWorkspace.Authentication;

/// <summary>Represents the stored OAuth 2.0 credential state for an authenticated Google Workspace user.</summary>
public sealed class GoogleAuthenticationResult
{
    /// <summary>Initializes a new <see cref="GoogleAuthenticationResult"/>.</summary>
    [JsonConstructor]
    public GoogleAuthenticationResult(
        string accessToken,
        DateTimeOffset expiresAtUtc,
        string? refreshToken = null,
        IReadOnlyList<string>? grantedScopes = null,
        string? accountEmail = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accessToken);
        AccessToken = accessToken;
        ExpiresAtUtc = expiresAtUtc;
        RefreshToken = string.IsNullOrWhiteSpace(refreshToken) ? null : refreshToken;
        GrantedScopes = grantedScopes ?? Array.Empty<string>();
        AccountEmail = string.IsNullOrWhiteSpace(accountEmail) ? null : accountEmail.Trim();
    }

    /// <summary>Gets the bearer access token.</summary>
    public string AccessToken { get; }

    /// <summary>Gets the UTC expiration timestamp for <see cref="AccessToken"/>.</summary>
    public DateTimeOffset ExpiresAtUtc { get; }

    /// <summary>Gets the optional refresh token.</summary>
    public string? RefreshToken { get; }

    /// <summary>Gets the granted OAuth scopes.</summary>
    public IReadOnlyList<string> GrantedScopes { get; }

    /// <summary>Gets the optional authenticated user email.</summary>
    public string? AccountEmail { get; }

    /// <summary>Returns whether the access token is expired or within the refresh margin.</summary>
    public bool IsExpired(DateTimeOffset nowUtc, TimeSpan? margin = null) =>
        nowUtc + (margin ?? TimeSpan.FromMinutes(2)) >= ExpiresAtUtc;
}
