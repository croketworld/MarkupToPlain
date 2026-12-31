using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace MarkupToPlain.CLI.Commands;

internal static class CommandDispatcher
{
    private const string ImportListMenuOption = "2";
    private const string ExitMenuOption = "3";

    public static async Task<int> RunAsync(
        string[] args,
        CliContext context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(context);

        var previousUiCulture = CultureInfo.CurrentUICulture;
        var previousCulture = CultureInfo.CurrentCulture;
        try
        {
            return await RunCoreAsync(args, context, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            await context.Error.WriteLineAsync(UiText.Format(UiText.UnexpectedError, ex.Message).AsMemory(), CancellationToken.None).ConfigureAwait(false);
            return CliExitCodes.RuntimeError;
        }
        finally
        {
            CultureInfo.CurrentUICulture = previousUiCulture;
            CultureInfo.CurrentCulture = previousCulture;
        }
    }

    private static async Task<int> RunCoreAsync(
        string[] args,
        CliContext context,
        CancellationToken cancellationToken)
    {
        if (!CliOptions.TryParse(args, out var cli, out var parseError))
        {
            await context.Error.WriteLineAsync(parseError.AsMemory(), cancellationToken).ConfigureAwait(false);
            return CliExitCodes.InvalidUsage;
        }

        CliOptions.ApplyCultureIfSpecified(cli.Language);

        if (cli.ShowHelp)
        {
            await context.Output.WriteLineAsync(UiText.Help.AsMemory(), cancellationToken).ConfigureAwait(false);
            return CliExitCodes.Success;
        }

        if (cli.IsLegacyInvocation && cli.Inputs.Count == 0)
        {
            cli = await ResolveLegacyInteractiveAsync(cli, context, cancellationToken).ConfigureAwait(false);
        }

        if (cli.IsLegacyInvocation && cli.Inputs.Count == 0)
        {
            return CliExitCodes.Success;
        }

        return await DispatchCommandAsync(cli, context, cancellationToken).ConfigureAwait(false);
    }

    private static Task<int> DispatchCommandAsync(
        CliOptions cli,
        CliContext context,
        CancellationToken cancellationToken) =>
        cli.Command switch
        {
            CliOptions.CommandConvert or CliOptions.CommandClean => ConvertCommand.ExecuteAsync(cli, context, cancellationToken),
            CliOptions.CommandInspect => InspectCommand.ExecuteAsync(cli, context, cancellationToken),
            CliOptions.CommandValidate => ValidateCommand.ExecuteAsync(cli, context, cancellationToken),
            CliOptions.CommandFormats => FormatsCommand.ExecuteAsync(cli, context, cancellationToken),
            CliOptions.CommandBatch => BatchCommand.ExecuteAsync(cli, context, cancellationToken),
            _ => WriteUnknownCommandAsync(cli.Command, context)
        };

    private static async Task<CliOptions> ResolveLegacyInteractiveAsync(
        CliOptions cli,
        CliContext context,
        CancellationToken cancellationToken)
    {
        if (cli.Silent)
        {
            return cli;
        }

        var menuInputs = await PromptInteractiveMenuAsync(context, cancellationToken).ConfigureAwait(false);
        return new CliOptions
        {
            Command = CliOptions.CommandClean,
            Inputs = menuInputs,
            Output = cli.Output,
            Language = cli.Language,
            Silent = cli.Silent,
            IsLegacyInvocation = true
        };
    }

    private static async Task<int> WriteUnknownCommandAsync(string command, CliContext context)
    {
        await context.Error.WriteLineAsync(string.Concat(UiText.UnknownCommandError, command)).ConfigureAwait(false);
        return CliExitCodes.InvalidUsage;
    }

    private static async Task<List<string>> PromptInteractiveMenuAsync(CliContext context, CancellationToken cancellationToken)
    {
        await context.Output.WriteLineAsync(UiText.Menu.AsMemory(), cancellationToken).ConfigureAwait(false);
        await context.Output.WriteAsync(UiText.OptionPrompt.AsMemory(), cancellationToken).ConfigureAwait(false);
        var option = await context.Input.ReadLineAsync(cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(option) || string.Equals(option.Trim(), ExitMenuOption, StringComparison.Ordinal))
        {
            return [];
        }

        await context.Output.WriteAsync(UiText.PathPrompt.AsMemory(), cancellationToken).ConfigureAwait(false);
        var path = await context.Input.ReadLineAsync(cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(path))
        {
            return [];
        }

        var trimmed = path.Trim();
        if (string.Equals(option.Trim(), ImportListMenuOption, StringComparison.Ordinal) && File.Exists(trimmed))
        {
            return await ReadNonEmptyLinesAsync(trimmed, cancellationToken).ConfigureAwait(false);
        }

        return [trimmed];
    }

    private static async Task<List<string>> ReadNonEmptyLinesAsync(string path, CancellationToken cancellationToken)
    {
        var lines = await File.ReadAllLinesAsync(path, cancellationToken).ConfigureAwait(false);
        var list = new List<string>();
        for (var i = 0; i < lines.Length; i++)
        {
            AddTrimmedIfNonEmpty(list, lines[i]);
        }

        return list;
    }

    private static void AddTrimmedIfNonEmpty(List<string> list, string line)
    {
        if (!string.IsNullOrWhiteSpace(line))
        {
            list.Add(line.Trim());
        }
    }
}
