using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace MarkupToPlain.GoogleWorkspace.Authentication;

/// <summary>Manages OAuth 2.0 PKCE user authorization, token refresh, status inspection, and token revocation.</summary>
public sealed class GoogleAuthorizationService
{
    private readonly HttpClient _httpClient;
    private readonly IGoogleCredentialStore _credentialStore;
    private readonly TimeProvider _timeProvider;

    /// <summary>Initializes a new <see cref="GoogleAuthorizationService"/>.</summary>
    public GoogleAuthorizationService(
        HttpClient httpClient,
        IGoogleCredentialStore credentialStore,
        TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentNullException.ThrowIfNull(credentialStore);
        _httpClient = httpClient;
        _credentialStore = credentialStore;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>Creates a fresh PKCE code verifier and SHA-256 S256 challenge pair.</summary>
    public static (string CodeVerifier, string CodeChallenge) CreatePkceChallengePair()
    {
        Span<byte> random = stackalloc byte[32];
        RandomNumberGenerator.Fill(random);
        var verifier = Base64UrlEncode(random);
        var hash = SHA256.HashData(Encoding.ASCII.GetBytes(verifier));
        var challenge = Base64UrlEncode(hash);
        return (verifier, challenge);
    }

    /// <summary>Builds the interactive Google OAuth 2.0 user consent authorization URI using PKCE.</summary>
    public static Uri BuildAuthorizationUri(GoogleOAuthOptions options, string state, string codeChallenge)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        ArgumentException.ThrowIfNullOrWhiteSpace(state);
        ArgumentException.ThrowIfNullOrWhiteSpace(codeChallenge);

        var scopeString = string.Join(' ', options.Scopes);
        var query = string.Concat(
            "?response_type=code",
            "&client_id=", Uri.EscapeDataString(options.ClientId),
            "&redirect_uri=", Uri.EscapeDataString(options.RedirectEndpoint.ToString()),
            "&scope=", Uri.EscapeDataString(scopeString),
            "&state=", Uri.EscapeDataString(state),
            "&code_challenge=", Uri.EscapeDataString(codeChallenge),
            "&code_challenge_method=S256",
            "&access_type=offline");

        var builder = new UriBuilder(options.AuthorizationEndpoint) { Query = query.TrimStart('?') };
        return builder.Uri;
    }

    /// <summary>Exchanges an authorization code and PKCE verifier for access and refresh tokens.</summary>
    public async Task<GoogleAuthenticationResult> ExchangeCodeAsync(
        GoogleOAuthOptions options,
        string authorizationCode,
        string codeVerifier,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        ArgumentException.ThrowIfNullOrWhiteSpace(authorizationCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(codeVerifier);

        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["client_id"] = options.ClientId,
            ["code"] = authorizationCode,
            ["code_verifier"] = codeVerifier,
            ["redirect_uri"] = options.RedirectEndpoint.ToString()
        });

        using var response = await _httpClient.PostAsync(options.TokenEndpoint, form, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        var result = ParseTokenResponse(json, existingRefreshToken: null, options.Scopes);
        await _credentialStore.SaveAsync(result, cancellationToken).ConfigureAwait(false);
        return result;
    }

    /// <summary>Returns a valid access token, refreshing automatically when needed.</summary>
    public async Task<GoogleAuthenticationResult?> GetValidCredentialAsync(
        GoogleOAuthOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        var current = await _credentialStore.LoadAsync(cancellationToken).ConfigureAwait(false);
        if (current is null)
        {
            return null;
        }

        if (!current.IsExpired(_timeProvider.GetUtcNow()))
        {
            return current;
        }

        if (string.IsNullOrWhiteSpace(current.RefreshToken))
        {
            return null;
        }

        return await RefreshAsync(options, current.RefreshToken, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Refreshes credentials using a stored refresh token.</summary>
    public async Task<GoogleAuthenticationResult> RefreshAsync(
        GoogleOAuthOptions options,
        string refreshToken,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        ArgumentException.ThrowIfNullOrWhiteSpace(refreshToken);

        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["client_id"] = options.ClientId,
            ["refresh_token"] = refreshToken
        });

        using var response = await _httpClient.PostAsync(options.TokenEndpoint, form, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        var result = ParseTokenResponse(json, refreshToken, options.Scopes);
        await _credentialStore.SaveAsync(result, cancellationToken).ConfigureAwait(false);
        return result;
    }

    /// <summary>Revokes stored OAuth credentials remotely when possible and clears local credential storage.</summary>
    public async Task LogoutAsync(GoogleOAuthOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        var current = await _credentialStore.LoadAsync(cancellationToken).ConfigureAwait(false);

        if (current is not null)
        {
            var tokenToRevoke = current.RefreshToken ?? current.AccessToken;
            using var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["token"] = tokenToRevoke
            });

            _ = await TryPostRevokeAsync(options.RevocationEndpoint, form, cancellationToken).ConfigureAwait(false);
        }

        await _credentialStore.ClearAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Reads current local authentication status without leaking secret tokens.</summary>
    public Task<GoogleAuthenticationResult?> GetStatusAsync(CancellationToken cancellationToken = default) =>
        _credentialStore.LoadAsync(cancellationToken);

    private async Task<bool> TryPostRevokeAsync(Uri endpoint, HttpContent content, CancellationToken cancellationToken)
    {
        HttpResponseMessage? response;
        try
        {
            response = await _httpClient.PostAsync(endpoint, content, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException)
        {
            return false;
        }

        using var ownedResponse = response;
        return ownedResponse.IsSuccessStatusCode;
    }

    private GoogleAuthenticationResult ParseTokenResponse(
        string json,
        string? existingRefreshToken,
        IReadOnlyList<string> defaultScopes)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        var accessToken = root.GetProperty("access_token").GetString()
            ?? throw new InvalidOperationException("OAuth token response is missing access_token.");
        var expiresIn = root.TryGetProperty("expires_in", out var expProp) ? expProp.GetInt32() : 3600;
        var refreshToken = root.TryGetProperty("refresh_token", out var refProp) ? refProp.GetString() : existingRefreshToken;
        var scopeStr = root.TryGetProperty("scope", out var scopeProp) ? scopeProp.GetString() : null;
        var scopes = string.IsNullOrWhiteSpace(scopeStr)
            ? defaultScopes
            : scopeStr.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        var expiresAt = _timeProvider.GetUtcNow().AddSeconds(Math.Max(1, expiresIn));
        return new GoogleAuthenticationResult(accessToken, expiresAt, refreshToken, scopes);
    }

    private static string Base64UrlEncode(ReadOnlySpan<byte> bytes) =>
        Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
}
