using System;
using System.IO;
using System.Threading.Tasks;
using MarkupToPlain.CLI.Commands;
using MarkupToPlain.Formats;
using Xunit;

namespace MarkupToPlain.CLI.Tests;

/// <summary>Integration tests for CLI batch processing.</summary>
public sealed class CliBatchTests
{
    /// <summary>Verifies batch command rejects duplicate output paths before executing any conversion.</summary>
    [Fact]
    public static async Task BatchCommandRejectsDuplicateTargetsBeforeRunning()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"mtp-batch-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var src = Path.Combine(tempDir, "a.md");
            await File.WriteAllTextAsync(src, "# A").ConfigureAwait(true);

            var manifestPath = Path.Combine(tempDir, "manifest.json");
            await File.WriteAllTextAsync(manifestPath, """
                {
                  "version": "1.0",
                  "maxConcurrency": 2,
                  "items": [
                    { "input": "a.md", "to": "txt", "output": "same.txt" },
                    { "input": "a.md", "to": "txt", "output": "same.txt" }
                  ]
                }
                """).ConfigureAwait(true);

            using var stdout = new StringWriter();
            using var stderr = new StringWriter();
            var ctx = new CliContext(FormatCatalog.CreateDefaultEngine(), TextReader.Null, stdout, stderr);
            var code = await CommandDispatcher.RunAsync(["batch", manifestPath, "--lang", "en-GB"], ctx).ConfigureAwait(true);

            Assert.Equal(CliExitCodes.ValidationOrLossFailure, code);
            Assert.Contains("duplicate target", stderr.ToString(), StringComparison.OrdinalIgnoreCase);
            Assert.False(File.Exists(Path.Combine(tempDir, "same.txt")));

            using var esOut = new StringWriter();
            using var esErr = new StringWriter();
            var esCtx = new CliContext(FormatCatalog.CreateDefaultEngine(), TextReader.Null, esOut, esErr);
            var esCode = await CommandDispatcher.RunAsync(["batch", manifestPath, "--lang", "es-ES"], esCtx).ConfigureAwait(true);

            Assert.Equal(CliExitCodes.ValidationOrLossFailure, esCode);
            Assert.Contains("destino duplicado", esErr.ToString(), StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    /// <summary>Verifies batch command processes valid manifest items and emits JSON report output.</summary>
    [Fact]
    public static async Task BatchCommandConvertsValidManifestItemsAndReportsJson()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"mtp-batch-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            await File.WriteAllTextAsync(Path.Combine(tempDir, "doc.md"), "# Batch\nContent here.").ConfigureAwait(true);
            var manifestPath = Path.Combine(tempDir, "manifest.json");
            await File.WriteAllTextAsync(manifestPath, """
                {
                  "version": "1.0",
                  "maxConcurrency": 2,
                  "items": [
                    { "input": "doc.md", "to": "txt", "output": "out/doc.txt", "overwrite": true }
                  ]
                }
                """).ConfigureAwait(true);

            using var stdout = new StringWriter();
            using var stderr = new StringWriter();
            var ctx = new CliContext(FormatCatalog.CreateDefaultEngine(), TextReader.Null, stdout, stderr);
            var code = await CommandDispatcher.RunAsync(["batch", manifestPath, "--json"], ctx).ConfigureAwait(true);

            Assert.Equal(CliExitCodes.Success, code);
            Assert.True(File.Exists(Path.Combine(tempDir, "out", "doc.txt")));
            Assert.Contains("Succeeded", stdout.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    /// <summary>Verifies that two files with the same name and different formats are both kept, even with --overwrite.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public static async Task FilesWithTheSameNameAreBothKept(bool overwrite)
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"mtp-names-{Guid.NewGuid():N}");
        var output = Path.Combine(tempDir, "out");
        Directory.CreateDirectory(tempDir);

        try
        {
            await File.WriteAllTextAsync(Path.Combine(tempDir, "a.md"), "# Uno").ConfigureAwait(true);
            await File.WriteAllTextAsync(Path.Combine(tempDir, "a.html"), "<h1>Dos</h1>").ConfigureAwait(true);
            await File.WriteAllTextAsync(Path.Combine(tempDir, "b.md"), "# Tres").ConfigureAwait(true);

            using var stdout = new StringWriter();
            using var stderr = new StringWriter();
            var ctx = new CliContext(FormatCatalog.CreateDefaultEngine(), TextReader.Null, stdout, stderr);
            string[] args = ["clean", tempDir, "--output", output, .. overwrite ? ["--overwrite"] : Array.Empty<string>()];
            Assert.Equal(CliExitCodes.Success, await CommandDispatcher.RunAsync(args, ctx).ConfigureAwait(true));

            Assert.Equal("Uno", (await File.ReadAllTextAsync(Path.Combine(output, "a.md.txt")).ConfigureAwait(true)).Trim());
            Assert.Equal("Dos", (await File.ReadAllTextAsync(Path.Combine(output, "a.html.txt")).ConfigureAwait(true)).Trim());
            Assert.Equal("Tres", (await File.ReadAllTextAsync(Path.Combine(output, "b.txt")).ConfigureAwait(true)).Trim());
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    /// <summary>Verifies that an option that no format has is an error and not ignored.</summary>
    [Theory]
    [InlineData("delimiter=;", CliExitCodes.Success)]
    [InlineData("delimiter=;;sheet=Uno", CliExitCodes.Success)]
    [InlineData("delimiter=abc", CliExitCodes.InvalidUsage)]
    [InlineData("other=1", CliExitCodes.InvalidUsage)]
    [InlineData("sheet", CliExitCodes.InvalidUsage)]
    public static async Task FormatOptionsAreChecked(string value, int expected)
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        using var stdin = new StringReader("a;b\n1;2\n");
        var ctx = new CliContext(FormatCatalog.CreateDefaultEngine(), stdin, stdout, stderr);
        Assert.Equal(expected, await CommandDispatcher.RunAsync(["convert", "-", "--from", "csv", "--to", "json", "--output", "-", "--format-options", value], ctx).ConfigureAwait(true));
    }
}