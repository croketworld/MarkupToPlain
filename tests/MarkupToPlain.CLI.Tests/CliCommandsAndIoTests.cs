using System;
using System.IO;
using System.Threading.Tasks;
using MarkupToPlain.CLI.Commands;
using MarkupToPlain.Formats;
using Xunit;

namespace MarkupToPlain.CLI.Tests;

/// <summary>Integration tests for CLI commands, input/output routing, and bilingual localization.</summary>
public sealed class CliCommandsAndIoTests
{
    /// <summary>Verifies formats command outputs uppercase registered format identifiers in JSON.</summary>
    [Fact]
    public static async Task FormatsCommandOutputsRegisteredFormatsInJson()
    {
        var (code, stdout, stderr) = await RunCliAsync(["formats", "--json"]).ConfigureAwait(true);

        Assert.Equal(CliExitCodes.Success, code);
        Assert.Equal(string.Empty, stderr);
        Assert.Contains("\"HTML\"", stdout, StringComparison.Ordinal);
        Assert.Contains("\"MARKDOWN\"", stdout, StringComparison.Ordinal);
        Assert.Contains("\"ODT\"", stdout, StringComparison.Ordinal);
    }

    /// <summary>Verifies convert command reads stdin and writes plain text to stdout.</summary>
    [Fact]
    public static async Task ConvertCommandSupportsStandardInputAndOutput()
    {
        var (code, stdout, stderr) = await RunCliAsync(
            ["convert", "-", "--from", "html", "--to", "txt", "--output", "-"],
            stdinContent: "<h1>Title</h1><p>Plain paragraph</p>").ConfigureAwait(true);

        Assert.Equal(CliExitCodes.Success, code);
        Assert.Equal(string.Empty, stderr);
        Assert.Contains("Title", stdout, StringComparison.Ordinal);
        Assert.Contains("Plain paragraph", stdout, StringComparison.Ordinal);
    }

    /// <summary>Verifies validate command exits with code 2 when XML contains a blocked DTD.</summary>
    [Fact]
    public static async Task ValidateCommandReturnsExitCodeTwoOnBlockedDtd()
    {
        var tempDir = CreateTempDir();
        try
        {
            var xmlPath = Path.Combine(tempDir, "bad.xml");
            await File.WriteAllTextAsync(xmlPath, "<!DOCTYPE r [<!ENTITY e \"x\">]><r>&e;</r>").ConfigureAwait(true);

            var (code, stdout, _) = await RunCliAsync(["validate", xmlPath, "--json"]).ConfigureAwait(true);

            Assert.Equal(CliExitCodes.ValidationOrLossFailure, code);
            Assert.Contains("\"valid\": false", stdout, StringComparison.Ordinal);
            Assert.Contains("MTP0012", stdout, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    /// <summary>Verifies clean command filters files with include/exclude patterns and respects dry-run.</summary>
    [Fact]
    public static async Task CleanCommandRespectsIncludeExcludeFiltersAndDryRun()
    {
        var tempDir = CreateTempDir();
        try
        {
            var inputDir = Path.Combine(tempDir, "in");
            var outputDir = Path.Combine(tempDir, "out");
            Directory.CreateDirectory(inputDir);

            await File.WriteAllTextAsync(Path.Combine(inputDir, "keep.md"), "# Keep\nHello.").ConfigureAwait(true);
            await File.WriteAllTextAsync(Path.Combine(inputDir, "skip.md"), "# Skip\nIgnored.").ConfigureAwait(true);

            var (dryCode, dryOut, _) = await RunCliAsync([
                "clean", inputDir,
                "--include", "*.md",
                "--exclude", "skip.*",
                "--output", outputDir,
                "--dry-run"
            ]).ConfigureAwait(true);

            Assert.Equal(CliExitCodes.Success, dryCode);
            Assert.Contains("[DRY-RUN]", dryOut, StringComparison.Ordinal);
            Assert.False(File.Exists(Path.Combine(outputDir, "keep.txt")));

            var (realCode, _, _) = await RunCliAsync([
                "clean", inputDir,
                "--include", "*.md",
                "--exclude", "skip.*",
                "--output", outputDir
            ]).ConfigureAwait(true);

            Assert.Equal(CliExitCodes.Success, realCode);
            Assert.True(File.Exists(Path.Combine(outputDir, "keep.txt")));
            Assert.False(File.Exists(Path.Combine(outputDir, "skip.txt")));
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    /// <summary>Verifies silent mode exits cleanly and --lang switches help and error messages between es-ES and en-GB.</summary>
    [Fact]
    public static async Task SilentWithNoArgsExitsZeroWithoutPromptingAndHelpLocalizesViaLanguageOption()
    {
        var (code, stdout, stderr) = await RunCliAsync(["--silent"]).ConfigureAwait(true);
        Assert.Equal(CliExitCodes.Success, code);
        Assert.Equal(string.Empty, stdout);
        Assert.Equal(string.Empty, stderr);

        var (enCode, enOut, _) = await RunCliAsync(["--help", "--lang", "en-GB"]).ConfigureAwait(true);
        Assert.Equal(CliExitCodes.Success, enCode);
        Assert.Contains("Commands:", enOut, StringComparison.Ordinal);
        Assert.Contains("--language", enOut, StringComparison.Ordinal);

        var (esCode, esOut, _) = await RunCliAsync(["--help", "--language", "es-ES"]).ConfigureAwait(true);
        Assert.Equal(CliExitCodes.Success, esCode);
        Assert.Contains("Comandos:", esOut, StringComparison.Ordinal);

        var (esErrCode, _, esErr) = await RunCliAsync(["convert", "--loss-policy", "invalid", "--lang", "es-ES"]).ConfigureAwait(true);
        Assert.Equal(CliExitCodes.InvalidUsage, esErrCode);
        Assert.Contains("Política de pérdida no válida", esErr, StringComparison.Ordinal);

        var (badLangCode, _, badLangErr) = await RunCliAsync(["--lang", "fr-FR"]).ConfigureAwait(true);
        Assert.Equal(CliExitCodes.InvalidUsage, badLangCode);
        Assert.Contains("fr-FR", badLangErr, StringComparison.Ordinal);
    }

    private static async Task<(int Code, string StdOut, string StdErr)> RunCliAsync(string[] args, string stdinContent = "")
    {
        using var stdin = new StringReader(stdinContent);
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        var ctx = new CliContext(FormatCatalog.CreateDefaultEngine(), stdin, stdout, stderr);
        var code = await CommandDispatcher.RunAsync(args, ctx).ConfigureAwait(true);
        return (code, stdout.ToString(), stderr.ToString());
    }

    private static string CreateTempDir()
    {
        var path = Path.Combine(Path.GetTempPath(), $"mtp-cli-{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        return path;
    }
}
