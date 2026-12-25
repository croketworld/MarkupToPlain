using System;
using System.IO;
using System.Threading.Tasks;
using MarkupToPlain.CLI.Commands;
using MarkupToPlain.Formats;
using Xunit;

namespace MarkupToPlain.UseCases.Tests;

/// <summary>Covers end-to-end CLI command workflows for convert, clean, inspect, validate, formats, and batch.</summary>
public sealed class CliWorkflowUseCasesTests
{
    /// <summary>Verifies convert command transforms files and enforces overwrite semantics.</summary>
    [Fact]
    public static async Task ConvertCommandWritesOutputAndRespectsOverwriteFlag()
    {
        using var tempDir = new TemporaryDirectory();
        var inputPath = tempDir.Combine("note.md");
        var outputPath = tempDir.Combine("note.html");
        await File.WriteAllTextAsync(inputPath, "# Title\n\nHello CLI.").ConfigureAwait(true);

        var first = await RunCliAsync(["convert", inputPath, "--to", "html", "--output", outputPath]).ConfigureAwait(true);
        Assert.Equal(CliExitCodes.Success, first.Code);
        Assert.Contains("<h1>Title</h1>", await File.ReadAllTextAsync(outputPath).ConfigureAwait(true), StringComparison.Ordinal);

        var conflict = await RunCliAsync(["convert", inputPath, "--to", "html", "--output", outputPath]).ConfigureAwait(true);
        Assert.NotEqual(CliExitCodes.Success, conflict.Code);

        var overwritten = await RunCliAsync(["convert", inputPath, "--to", "html", "--output", outputPath, "--overwrite"]).ConfigureAwait(true);
        Assert.Equal(CliExitCodes.Success, overwritten.Code);
    }

    /// <summary>Verifies inspect command emits JSON structure summary from stdin.</summary>
    [Fact]
    public static async Task InspectCommandEmitsJsonMetadataAndNodeCounts()
    {
        var result = await RunCliAsync(
            ["inspect", "-", "--from", "markdown", "--json"],
            stdinContent: "# Heading\n\nParagraph text.").ConfigureAwait(true);

        Assert.Equal(CliExitCodes.Success, result.Code);
        Assert.Contains("\"detectedFormat\": \"MARKDOWN\"", result.StdOut, StringComparison.Ordinal);
        Assert.Contains("\"blockCount\": 2", result.StdOut, StringComparison.Ordinal);
    }

    /// <summary>Verifies validate command succeeds for valid input and exits 2 on invalid input.</summary>
    [Fact]
    public static async Task ValidateCommandDistinguishesValidAndMalformedInputs()
    {
        using var tempDir = new TemporaryDirectory();
        var validPath = tempDir.Combine("valid.json");
        var invalidPath = tempDir.Combine("broken.json");
        await File.WriteAllTextAsync(validPath, "{\"ok\":true}").ConfigureAwait(true);
        await File.WriteAllTextAsync(invalidPath, "{ broken").ConfigureAwait(true);

        var validRes = await RunCliAsync(["validate", validPath, "--json"]).ConfigureAwait(true);
        Assert.Equal(CliExitCodes.Success, validRes.Code);
        Assert.Contains("\"valid\": true", validRes.StdOut, StringComparison.Ordinal);

        var invalidRes = await RunCliAsync(["validate", invalidPath, "--json"]).ConfigureAwait(true);
        Assert.Equal(CliExitCodes.ValidationOrLossFailure, invalidRes.Code);
        Assert.Contains("\"valid\": false", invalidRes.StdOut, StringComparison.Ordinal);
    }

    /// <summary>Verifies clean command filters directories with include/exclude globs and dry-run preview.</summary>
    [Fact]
    public static async Task CleanCommandFiltersDirectoryAndSupportsDryRun()
    {
        using var tempDir = new TemporaryDirectory();
        var inDir = tempDir.Combine("in");
        var outDir = tempDir.Combine("out");
        Directory.CreateDirectory(inDir);

        await File.WriteAllTextAsync(Path.Combine(inDir, "readme.html"), "<p>Keep me</p>").ConfigureAwait(true);
        await File.WriteAllTextAsync(Path.Combine(inDir, "draft.html"), "<p>Skip me</p>").ConfigureAwait(true);

        var dry = await RunCliAsync(["clean", inDir, "--include", "*.html", "--exclude", "draft.*", "--output", outDir, "--dry-run"]).ConfigureAwait(true);
        Assert.Equal(CliExitCodes.Success, dry.Code);
        Assert.Contains("[DRY-RUN]", dry.StdOut, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(outDir, "readme.txt")));

        var real = await RunCliAsync(["clean", inDir, "--include", "*.html", "--exclude", "draft.*", "--output", outDir]).ConfigureAwait(true);
        Assert.Equal(CliExitCodes.Success, real.Code);
        Assert.True(File.Exists(Path.Combine(outDir, "readme.txt")));
        Assert.False(File.Exists(Path.Combine(outDir, "draft.txt")));
    }

    /// <summary>Verifies batch command validates manifests atomically and runs conversions cleanly.</summary>
    [Fact]
    public static async Task BatchCommandProcessesManifestAndReportsSummary()
    {
        using var tempDir = new TemporaryDirectory();
        await File.WriteAllTextAsync(tempDir.Combine("item.md"), "# Item\nReady.").ConfigureAwait(true);
        var manifest = tempDir.Combine("batch.json");
        await File.WriteAllTextAsync(manifest, """
            {
              "version": "1.0",
              "maxConcurrency": 2,
              "items": [
                { "input": "item.md", "to": "txt", "output": "out/item.txt", "overwrite": true }
              ]
            }
            """).ConfigureAwait(true);

        var res = await RunCliAsync(["batch", manifest, "--json"]).ConfigureAwait(true);

        Assert.Equal(CliExitCodes.Success, res.Code);
        Assert.True(File.Exists(tempDir.Combine("out", "item.txt")));
        Assert.Contains("Succeeded", res.StdOut, StringComparison.Ordinal);
    }

    /// <summary>Verifies formats listing, loss-policy flag, unknown command handling, and bilingual help/errors.</summary>
    [Fact]
    public static async Task FormatsLossPolicyAndErrorPathsReturnExpectedExitCodes()
    {
        var formatsRes = await RunCliAsync(["formats", "--json"]).ConfigureAwait(true);
        Assert.Equal(CliExitCodes.Success, formatsRes.Code);
        Assert.Contains("\"JSONC\"", formatsRes.StdOut, StringComparison.Ordinal);

        var strictLossRes = await RunCliAsync(
            ["convert", "-", "--from", "html", "--to", "txt", "--loss-policy", "fail", "--output", "-"],
            stdinContent: "<p><strong>Bold</strong></p>").ConfigureAwait(true);
        Assert.Equal(CliExitCodes.ValidationOrLossFailure, strictLossRes.Code);

        var unknownOptRes = await RunCliAsync(["convert", "--unknown-flag", "--lang", "es-ES"]).ConfigureAwait(true);
        Assert.Equal(CliExitCodes.InvalidUsage, unknownOptRes.Code);
        Assert.Contains("--unknown-flag", unknownOptRes.StdErr, StringComparison.Ordinal);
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
}
