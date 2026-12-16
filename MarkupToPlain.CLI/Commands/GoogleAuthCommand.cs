using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.GoogleWorkspace.Authentication;

namespace MarkupToPlain.CLI.Commands;

internal static class GoogleAuthCommand
{
    private const string ProviderGoogle = "google";
    private const string ActionStatus = "STATUS";
    private const string ActionLogout = "LOGOUT";
    private const string ActionLogin = "LOGIN";
    private const string OptionClientId = "--client-id";
    private const string OptionCode = "--code";
    private const string OptionVerifier = "--verifier";
    private const string ClientIdEnvVar = "MARKUPTOPLAIN_GOOGLE_CLIENT_ID";
    private const string FallbackLogoutClientId = "cli-client";
    private const string ScopeSeparator = ", ";
    private const string IsoDateFormat = "O";
    private const string GuidNoHyphensFormat = "N";
    private const int MinimumSubArgsCount = 2;

    public static async Task<int> ExecuteAsync(
        CliOptions cli,
        CliContext context,
        CancellationToken cancellationToken)
    {
        var args = cli.SubCommandArgs;
        if (args.Count < MinimumSubArgsCount || !string.Equals(args[0], ProviderGoogle, StringComparison.OrdinalIgnoreCase))
        {
            await context.Error.WriteLineAsync(UiText.GoogleAuthUsageError.AsMemory(), cancellationToken).ConfigureAwait(false);
            return CliExitCodes.InvalidUsage;
        }

        var action = args[1].ToUpperInvariant();
        var clientId = GetArgValue(args, OptionClientId) ?? Environment.GetEnvironmentVariable(ClientIdEnvVar) ?? string.Empty;
        var store = new GoogleCredentialStore();

        using var http = new HttpClient();
        var authService = new GoogleAuthorizationService(http, store);

        if (string.Equals(action, ActionStatus, StringComparison.Ordinal))
        {
            return await ExecuteStatusAsync(authService, context, cancellationToken).ConfigureAwait(false);
        }

        if (string.Equals(action, ActionLogout, StringComparison.Ordinal))
        {
            return await ExecuteLogoutAsync(authService, clientId, context, cancellationToken).ConfigureAwait(false);
        }

        if (string.Equals(action, ActionLogin, StringComparison.Ordinal))
        {
            return await ExecuteLoginAsync(authService, cli, args, clientId, context, cancellationToken).ConfigureAwait(false);
        }

        await context.Error.WriteLineAsync(UiText.Format(UiText.UnknownGoogleAuthActionError, action).AsMemory(), cancellationToken).ConfigureAwait(false);
        return CliExitCodes.InvalidUsage;
    }

    private static async Task<int> ExecuteStatusAsync(
        GoogleAuthorizationService authService,
        CliContext context,
        CancellationToken cancellationToken)
    {
        var status = await authService.GetStatusAsync(cancellationToken).ConfigureAwait(false);
        if (status is null)
        {
            await context.Output.WriteLineAsync(UiText.GoogleStatusNotAuthenticated.AsMemory(), cancellationToken).ConfigureAwait(false);
            return CliExitCodes.Success;
        }

        var expires = status.ExpiresAtUtc.ToString(IsoDateFormat, CultureInfo.InvariantCulture);
        var scopes = string.Join(ScopeSeparator, status.GrantedScopes);
        await context.Output.WriteLineAsync(UiText.Format(UiText.GoogleStatusAuthenticated, expires, scopes).AsMemory(), cancellationToken).ConfigureAwait(false);
        return CliExitCodes.Success;
    }

    private static async Task<int> ExecuteLogoutAsync(
        GoogleAuthorizationService authService,
        string clientId,
        CliContext context,
        CancellationToken cancellationToken)
    {
        var logoutOptions = new GoogleOAuthOptions { ClientId = string.IsNullOrWhiteSpace(clientId) ? FallbackLogoutClientId : clientId };
        await authService.LogoutAsync(logoutOptions, cancellationToken).ConfigureAwait(false);
        await context.Output.WriteLineAsync(UiText.GoogleCredentialsRevoked.AsMemory(), cancellationToken).ConfigureAwait(false);
        return CliExitCodes.Success;
    }

    private static async Task<int> ExecuteLoginAsync(
        GoogleAuthorizationService authService,
        CliOptions cli,
        IReadOnlyList<string> args,
        string clientId,
        CliContext context,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(clientId))
        {
            await context.Error.WriteLineAsync(UiText.MissingGoogleClientIdError.AsMemory(), cancellationToken).ConfigureAwait(false);
            return CliExitCodes.InvalidUsage;
        }

        var oauthOptions = new GoogleOAuthOptions { ClientId = clientId };
        var code = GetArgValue(args, OptionCode);
        var verifier = GetArgValue(args, OptionVerifier);

        if (!string.IsNullOrWhiteSpace(code) && !string.IsNullOrWhiteSpace(verifier))
        {
            var result = await authService.ExchangeCodeAsync(oauthOptions, code, verifier, cancellationToken).ConfigureAwait(false);
            var expires = result.ExpiresAtUtc.ToString(IsoDateFormat, CultureInfo.InvariantCulture);
            await context.Output.WriteLineAsync(UiText.Format(UiText.GoogleAuthenticatedSuccess, expires).AsMemory(), cancellationToken).ConfigureAwait(false);
            return CliExitCodes.Success;
        }

        var (generatedVerifier, challenge) = GoogleAuthorizationService.CreatePkceChallengePair();
        var state = Guid.NewGuid().ToString(GuidNoHyphensFormat);
        var uri = GoogleAuthorizationService.BuildAuthorizationUri(oauthOptions, state, challenge);
        await context.Output.WriteLineAsync(UiText.Format(UiText.GoogleOpenAuthUrlPrompt, uri).AsMemory(), cancellationToken).ConfigureAwait(false);
        if (!cli.Silent)
        {
            await context.Output.WriteLineAsync(UiText.Format(UiText.GoogleThenRunInstruction, clientId, generatedVerifier).AsMemory(), cancellationToken).ConfigureAwait(false);
        }

        return CliExitCodes.Success;
    }

    private static string? GetArgValue(IReadOnlyList<string> args, string name) =>
        Enumerable.Range(0, Math.Max(0, args.Count - 1))
            .Where(i => string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
            .Select(i => args[i + 1])
            .FirstOrDefault();
}
