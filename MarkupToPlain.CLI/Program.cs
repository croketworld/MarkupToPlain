using MarkupToPlain.CLI;
using MarkupToPlain.Core;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Xml;

return await App.RunAsync(args).ConfigureAwait(false);

internal static class App
{
    private const string HelpOption = "--help";
    private const string SilentOption = "--silent";
    private const string OutputOption = "--output";
    private const string OptionPrefix = "--";
    private const string ExitOption = "3";
    private const string TextExtension = ".txt";
    private const string AllFilesPattern = "*";

    /// <summary>Runs the MarkupToPlain command-line application.</summary>
    /// <param name="args">Command-line arguments.</param>
    /// <returns>Zero when processing succeeds; otherwise, a nonzero exit code.</returns>
    public static async Task<int> RunAsync(string[] args)
    {
        if (HasHelpOption(args))
            return await ShowHelpAsync().ConfigureAwait(false);

        var silent = args.Contains(SilentOption);
        var outputDirectory = GetOption(args, OutputOption);
        var inputs = GetInputs(args);
        if (ShouldShowMenu(inputs, silent))
            inputs = await MenuAsync().ConfigureAwait(false);

        return await ProcessInputsAsync(inputs, outputDirectory, silent).ConfigureAwait(false);
    }

    private static bool HasHelpOption(IEnumerable<string> args) => args.Contains(HelpOption);

    private static async Task<int> ShowHelpAsync()
    {
        await Console.Out.WriteLineAsync(UiText.Help).ConfigureAwait(false);
        return 0;
    }

    private static List<string> GetInputs(IEnumerable<string> args) =>
        [.. args.Where(value => !value.StartsWith(OptionPrefix, StringComparison.Ordinal))];

    private static bool ShouldShowMenu(List<string> inputs, bool silent) => inputs.Count == 0 && !silent;

    private static async Task<int> ProcessInputsAsync(IEnumerable<string> inputs, string? outputDirectory, bool silent)
    {
        var paths = Expand(inputs).ToArray();
        var cleaner = new MarkupTextCleaner();
        var errors = 0;

        foreach (var path in paths)
        {
            var succeeded = await ProcessPathAsync(path, outputDirectory, silent, cleaner).ConfigureAwait(false);
            errors += succeeded ? 0 : 1;
        }

        return errors == 0 ? 0 : 1;
    }

    private static async Task<bool> ProcessPathAsync(string path, string? outputDirectory, bool silent, ITextCleaner cleaner)
    {
        var source = await ReadFileAsync(path).ConfigureAwait(false);
        if (source is null)
            return false;

        var cleaned = await CleanContentAsync(path, source, cleaner).ConfigureAwait(false);
        if (cleaned is null)
            return false;

        var directory = outputDirectory ?? Path.GetDirectoryName(Path.GetFullPath(path))!;
        var target = GetTargetPath(directory, path);
        var directoryError = TryCreateDirectory(directory);
        if (directoryError is not null)
        {
            await WriteErrorAsync(string.Concat(directory, UiText.ErrorSeparator, directoryError.Message)).ConfigureAwait(false);
            return false;
        }

        var writeError = await TryWriteFileAsync(target, cleaned).ConfigureAwait(false);
        if (writeError is not null)
        {
            target = GetTargetPath(AppContext.BaseDirectory, path);
            writeError = await TryWriteFileAsync(target, cleaned).ConfigureAwait(false);
        }

        if (writeError is not null)
        {
            await WriteErrorAsync(writeError.Message).ConfigureAwait(false);
            return false;
        }

        await WriteSuccessAsync(path, target, silent).ConfigureAwait(false);
        return true;
    }

    private static async Task<string?> ReadFileAsync(string path)
    {
        string? content = null;
        Exception? error = null;
        try
        {
            content = await File.ReadAllTextAsync(path).ConfigureAwait(false);
        }
        catch (Exception exception) when (IsFileSystemException(exception))
        {
            error = exception;
        }

        if (error is not null)
            await WriteErrorAsync(string.Concat(path, UiText.ErrorSeparator, error.Message)).ConfigureAwait(false);

        return content;
    }

    private static async Task<string?> CleanContentAsync(string path, string content, ITextCleaner cleaner)
    {
        string? cleaned = null;
        Exception? error = null;
        try
        {
            cleaned = cleaner.Clean(content, Path.GetExtension(path));
        }
        catch (Exception exception) when (IsMarkupException(exception))
        {
            error = exception;
        }

        if (error is not null)
            await WriteErrorAsync(string.Concat(path, UiText.ErrorSeparator, error.Message)).ConfigureAwait(false);

        return cleaned;
    }

    private static Exception? TryCreateDirectory(string directory)
    {
        Exception? error = null;
        try
        {
            Directory.CreateDirectory(directory);
        }
        catch (Exception exception) when (IsFileSystemException(exception))
        {
            error = exception;
        }

        return error;
    }

    private static async Task<Exception?> TryWriteFileAsync(string path, string content)
    {
        Exception? error = null;
        try
        {
            await File.WriteAllTextAsync(path, content).ConfigureAwait(false);
        }
        catch (Exception exception) when (IsFileSystemException(exception))
        {
            error = exception;
        }

        return error;
    }

    private static bool IsFileSystemException(Exception exception) => exception is IOException or UnauthorizedAccessException;

    private static bool IsMarkupException(Exception exception) => exception is XmlException or JsonException;

    private static string GetTargetPath(string directory, string inputPath) =>
        Path.Combine(directory, Path.GetFileNameWithoutExtension(inputPath) + TextExtension);

    private static async Task WriteErrorAsync(string message) =>
        await Console.Error.WriteLineAsync(message).ConfigureAwait(false);

    private static async Task WriteSuccessAsync(string path, string target, bool silent)
    {
        if (silent)
            return;

        await Console.Out.WriteLineAsync(string.Concat(UiText.SuccessPrefix, path, UiText.SuccessSeparator, target)).ConfigureAwait(false);
    }

    private static async Task<List<string>> MenuAsync()
    {
        await Console.Out.WriteLineAsync(UiText.Menu).ConfigureAwait(false);
        await Console.Out.WriteAsync(UiText.OptionPrompt).ConfigureAwait(false);
        var option = await Console.In.ReadLineAsync().ConfigureAwait(false);
        if (ShouldExitMenu(option))
            return [];

        await Console.Out.WriteAsync(UiText.PathPrompt).ConfigureAwait(false);
        var path = await Console.In.ReadLineAsync().ConfigureAwait(false);
        return string.IsNullOrWhiteSpace(path) ? [] : [path];
    }

    private static bool ShouldExitMenu(string? option) => option == ExitOption || string.IsNullOrWhiteSpace(option);

    private static IEnumerable<string> Expand(IEnumerable<string> inputs) => inputs.SelectMany(ExpandInput);

    private static IEnumerable<string> ExpandInput(string input)
    {
        if (Directory.Exists(input))
            return Directory.EnumerateFiles(input, AllFilesPattern, SearchOption.AllDirectories);

        return ExpandFile(input);
    }

    private static IEnumerable<string> ExpandFile(string input) => File.Exists(input) ? [input] : [];

    private static string? GetOption(string[] args, string name)
    {
        var index = Array.IndexOf(args, name);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }
}

