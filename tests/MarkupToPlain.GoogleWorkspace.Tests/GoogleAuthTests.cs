using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.GoogleWorkspace.Authentication;
using Xunit;

namespace MarkupToPlain.GoogleWorkspace.Tests;

/// <summary>Unit tests for Google OAuth PKCE authorization, token refresh, and credential revocation.</summary>
public sealed class GoogleAuthTests
{
    /// <summary>Verifies authorization URI includes S256 PKCE challenge and drive.readonly scope.</summary>
    [Fact]
    public static void BuildAuthorizationUriIncludesPkceAndReadOnlyScope()
    {
        var (verifier, challenge) = GoogleAuthorizationService.CreatePkceChallengePair();
        Assert.False(string.IsNullOrWhiteSpace(verifier));
        Assert.False(string.IsNullOrWhiteSpace(challenge));
        Assert.NotEqual(verifier, challenge);

        var options = new GoogleOAuthOptions { ClientId = "test-client-id" };
        var uri = GoogleAuthorizationService.BuildAuthorizationUri(options, "state123", challenge);

        var query = uri.Query;
        Assert.Contains("code_challenge_method=S256", query, StringComparison.Ordinal);
        Assert.Contains("state=state123", query, StringComparison.Ordinal);
        Assert.Contains("drive.readonly", query, StringComparison.Ordinal);
    }

    /// <summary>Verifies code exchange refreshes expired tokens automatically and clears state on logout.</summary>
    [Fact]
    public static async Task ExchangeCodeRefreshesWhenExpiredAndClearsOnLogout()
    {
        var tempFile = Path.Combine(Path.GetTempPath(), $"mtp-auth-{Guid.NewGuid():N}.json");
        try
        {
            var store = new GoogleCredentialStore(tempFile);
            var callCount = 0;
            using var handler = new StubHttpHandler(request => HandleAuthRequest(request, ref callCount));

            using var httpClient = new HttpClient(handler);
            var time = new MutableTimeProvider(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
            var service = new GoogleAuthorizationService(httpClient, store, time);
            var options = new GoogleOAuthOptions { ClientId = "client-1" };

            var initial = await service.ExchangeCodeAsync(options, "auth-code", "verifier-abc").ConfigureAwait(true);
            Assert.Equal("tok1", initial.AccessToken);
            Assert.Equal("ref1", initial.RefreshToken);

            // Advance clock past expiration margin -> should refresh cleanly
            time.Advance(TimeSpan.FromSeconds(15));
            var refreshed = await service.GetValidCredentialAsync(options).ConfigureAwait(true);
            Assert.NotNull(refreshed);
            Assert.Equal("tok2", refreshed.AccessToken);
            Assert.Equal("ref1", refreshed.RefreshToken);

            // Logout -> revokes and deletes file
            await service.LogoutAsync(options).ConfigureAwait(true);
            Assert.Null(await service.GetStatusAsync().ConfigureAwait(true));
            Assert.False(File.Exists(tempFile));
        }
        finally
        {
            DeleteFileIfExists(tempFile);
        }
    }

    private static HttpResponseMessage HandleAuthRequest(HttpRequestMessage request, ref int callCount)
    {
        callCount++;
        if (request.RequestUri!.AbsoluteUri.Contains("/revoke", StringComparison.Ordinal))
        {
            return new HttpResponseMessage(HttpStatusCode.OK);
        }

        var tokenJson = callCount == 1
            ? "{\"access_token\":\"tok1\",\"expires_in\":10,\"refresh_token\":\"ref1\",\"scope\":\"https://www.googleapis.com/auth/drive.readonly\"}"
            : "{\"access_token\":\"tok2\",\"expires_in\":3600}";
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(tokenJson, Encoding.UTF8, "application/json")
        };
    }

    private static void DeleteFileIfExists(string path)
    {
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }
}
