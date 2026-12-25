using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Enumeration;
using System.Linq;

namespace MarkupToPlain.CLI.IO;

internal static class InputResolver
{
    private const string StandardInputToken = "-";
    private const string AllFilesPattern = "*";
    private const char WindowsDirectorySeparator = '\\';
    private const char UnixDirectorySeparator = '/';

    public static IReadOnlyList<ResolvedInput> Resolve(
        IReadOnlyList<string> rawInputs,
        IReadOnlyList<string> includes,
        IReadOnlyList<string> excludes,
        out IReadOnlyList<string> missingInputs)
    {
        ArgumentNullException.ThrowIfNull(rawInputs);
        ArgumentNullException.ThrowIfNull(includes);
        ArgumentNullException.ThrowIfNull(excludes);

        var resolved = new List<ResolvedInput>();
        var missing = new List<string>();
        var seenFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (var i = 0; i < rawInputs.Count; i++)
        {
            ResolveSingleEntry(rawInputs[i], includes, excludes, resolved, missing, seenFiles);
        }

        missingInputs = missing;
        return resolved;
    }

    private static void ResolveSingleEntry(
        string item,
        IReadOnlyList<string> includes,
        IReadOnlyList<string> excludes,
        List<ResolvedInput> resolved,
        List<string> missing,
        HashSet<string> seenFiles)
    {
        if (string.Equals(item, StandardInputToken, StringComparison.Ordinal))
        {
            resolved.Add(new ResolvedInput(StandardInputToken, null, null, IsStandardInput: true));
            return;
        }

        if (File.Exists(item))
        {
            AddResolvedFile(Path.GetFullPath(item), Path.GetDirectoryName(Path.GetFullPath(item)) ?? string.Empty, includes, excludes, resolved, seenFiles);
            return;
        }

        if (Directory.Exists(item))
        {
            ResolveDirectoryFiles(Path.GetFullPath(item), includes, excludes, resolved, seenFiles);
            return;
        }

        missing.Add(item);
    }

    private static void ResolveDirectoryFiles(
        string dirFull,
        IReadOnlyList<string> includes,
        IReadOnlyList<string> excludes,
        List<ResolvedInput> resolved,
        HashSet<string> seenFiles)
    {
        var files = Directory.EnumerateFiles(dirFull, AllFilesPattern, SearchOption.AllDirectories)
            .OrderBy(static p => p, StringComparer.OrdinalIgnoreCase);

        foreach (var file in files)
        {
            AddResolvedFile(file, dirFull, includes, excludes, resolved, seenFiles);
        }
    }

    private static void AddResolvedFile(
        string filePath,
        string baseDirectory,
        IReadOnlyList<string> includes,
        IReadOnlyList<string> excludes,
        List<ResolvedInput> resolved,
        HashSet<string> seenFiles)
    {
        if (MatchesFilters(filePath, baseDirectory, includes, excludes) && seenFiles.Add(filePath))
        {
            resolved.Add(new ResolvedInput(filePath, filePath, baseDirectory, IsStandardInput: false));
        }
    }

    private static bool MatchesFilters(
        string filePath,
        string baseDirectory,
        IReadOnlyList<string> includes,
        IReadOnlyList<string> excludes)
    {
        var relative = Path.GetRelativePath(baseDirectory, filePath).Replace(WindowsDirectorySeparator, UnixDirectorySeparator);
        var fileName = Path.GetFileName(filePath);

        if (includes.Count > 0 && !MatchesAnyPattern(includes, fileName, relative))
        {
            return false;
        }

        return !MatchesAnyPattern(excludes, fileName, relative);
    }

    private static bool MatchesAnyPattern(IReadOnlyList<string> patterns, string fileName, string relative) =>
        patterns.Any(pattern =>
            FileSystemName.MatchesSimpleExpression(pattern, fileName) ||
            FileSystemName.MatchesSimpleExpression(pattern, relative));
}
