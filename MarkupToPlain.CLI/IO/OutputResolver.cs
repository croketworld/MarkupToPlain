using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;

namespace MarkupToPlain.CLI.IO;

internal static class OutputResolver
{
    private const string StandardOutputOption = "-";
    private const string StandardInputFileName = "stdin";
    private const string ExtensionSeparator = ".";
    private const char ExtensionSeparatorChar = '.';
    private const string TempPrefix = ".tmp-";
    private const string TempSeparator = "-";
    private const string GuidNoHyphensFormat = "N";

    public static string? ResolveTargetFilePath(
        ResolvedInput input,
        string? outputOption,
        string targetExtension,
        bool multipleInputs)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetExtension);

        if (string.Equals(outputOption, StandardOutputOption, StringComparison.Ordinal))
        {
            return null;
        }

        var normalizedExt = targetExtension.StartsWith(ExtensionSeparatorChar, StringComparison.Ordinal)
            ? targetExtension
            : string.Concat(ExtensionSeparator, targetExtension);

        if (string.IsNullOrWhiteSpace(outputOption))
        {
            return ResolveInPlaceTarget(input, normalizedExt);
        }

        if (!multipleInputs && !Directory.Exists(outputOption) && !EndsWithDirectorySeparator(outputOption) && Path.HasExtension(outputOption))
        {
            return Path.GetFullPath(outputOption);
        }

        var outDir = Path.GetFullPath(outputOption);
        if (input.IsStandardInput || input.FilePath is null)
        {
            return Path.Combine(outDir, string.Concat(StandardInputFileName, normalizedExt));
        }

        var baseDir = input.BaseDirectory ?? Path.GetDirectoryName(input.FilePath)!;
        var relativeDir = Path.GetDirectoryName(Path.GetRelativePath(baseDir, input.FilePath)) ?? string.Empty;
        var targetName = string.Concat(Path.GetFileNameWithoutExtension(input.FilePath), normalizedExt);
        return string.IsNullOrEmpty(relativeDir)
            ? Path.Combine(outDir, targetName)
            : Path.Combine(outDir, relativeDir, targetName);
    }

    private static string? ResolveInPlaceTarget(ResolvedInput input, string normalizedExt)
    {
        if (input.IsStandardInput || input.FilePath is null)
        {
            return null;
        }

        var dir = Path.GetDirectoryName(input.FilePath)!;
        return Path.Combine(dir, string.Concat(Path.GetFileNameWithoutExtension(input.FilePath), normalizedExt));
    }

    /// <summary>Files such as "report.docx" and "report.pdf" keep their extension in the name, so neither replaces the other.</summary>
    public static string?[] SeparateSameNames(IReadOnlyList<ResolvedInput> inputs, string?[] targets)
    {
        var repeated = targets.OfType<string>().GroupBy(static t => t, StringComparer.OrdinalIgnoreCase)
            .Where(static g => g.Skip(1).Any()).Select(static g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return [.. targets.Select((target, i) => target is not null && repeated.Contains(target) && inputs[i].FilePath is { } source
            ? Path.Combine(Path.GetDirectoryName(target)!, Path.GetFileName(source) + Path.GetExtension(target))
            : target)];
    }

    public static bool HasCollisions(IReadOnlyList<string?> targetPaths, bool overwrite, out string? conflictPath)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        conflictPath = targetPaths.Select(path => FindCollisionPath(path, overwrite, seen))
            .FirstOrDefault(static found => found is not null);
        return conflictPath is not null;
    }

    private static string? FindCollisionPath(string? path, bool overwrite, HashSet<string> seen)
    {
        if (path is null)
        {
            return null;
        }

        var full = Path.GetFullPath(path);
        return !seen.Add(full) || (!overwrite && File.Exists(full)) ? full : null;
    }

    public static async Task<Exception?> WriteAtomicAsync(
        string targetPath,
        ConversionResult result,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(targetPath);
        ArgumentNullException.ThrowIfNull(result);

        var dir = Path.GetDirectoryName(targetPath);
        var dirError = TryCreateDirectoryIfNeeded(dir);
        if (dirError is not null)
        {
            return dirError;
        }

        var tempPath = Path.Combine(dir ?? Path.GetTempPath(), string.Concat(TempPrefix, Path.GetFileName(targetPath), TempSeparator, Guid.NewGuid().ToString(GuidNoHyphensFormat)));
        var bytes = result.BinaryContent.Length > 0
            ? result.BinaryContent.ToArray()
            : System.Text.Encoding.UTF8.GetBytes(result.Content ?? string.Empty);

        var writeError = await TryWriteBytesAsync(tempPath, bytes, cancellationToken).ConfigureAwait(false);
        if (writeError is not null)
        {
            TryDeleteSilently(tempPath);
            return writeError;
        }

        var moveError = TryMoveFile(tempPath, targetPath);
        if (moveError is not null)
        {
            TryDeleteSilently(tempPath);
            return moveError;
        }

        return null;
    }

    private static Exception? TryCreateDirectoryIfNeeded(string? directory) =>
        string.IsNullOrEmpty(directory) ? null : TryCreateDirectory(directory);

    private static Exception? TryCreateDirectory(string directory)
    {
        try
        {
            Directory.CreateDirectory(directory);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return ex;
        }
    }

    private static async Task<Exception?> TryWriteBytesAsync(string path, byte[] bytes, CancellationToken cancellationToken)
    {
        try
        {
            await File.WriteAllBytesAsync(path, bytes, cancellationToken).ConfigureAwait(false);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return ex;
        }
    }

    private static Exception? TryMoveFile(string sourcePath, string targetPath)
    {
        try
        {
            File.Move(sourcePath, targetPath, overwrite: true);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return ex;
        }
    }

    private static void TryDeleteSilently(string path)
    {
        if (!File.Exists(path))
        {
            return;
        }

        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
        }
    }

    private static bool EndsWithDirectorySeparator(string path) =>
        path.Length > 0 && (path[^1] == Path.DirectorySeparatorChar || path[^1] == Path.AltDirectorySeparatorChar);
}
