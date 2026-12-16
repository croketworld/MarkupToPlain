using System;
using System.IO;
using System.Threading.Tasks;
using MarkupToPlain.CLI.Commands;
using MarkupToPlain.Formats;
using Xunit;

namespace MarkupToPlain.CLI.Tests;

/// <summary>Integration tests for CLI batch processing and Google Workspace authentication commands.</summary>
public sealed class CliBatchAndAuthTests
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

    /// <summary>Verifies auth google login emits an authorization URL without prompts in silent mode.</summary>
    [Fact]
    public static async Task AuthGoogleLoginPrintsAuthorizationUriWithoutPromptingInSilentMode()
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        var ctx = new CliContext(FormatCatalog.CreateDefaultEngine(), TextReader.Null, stdout, stderr);

        var code = await CommandDispatcher.RunAsync(
            ["auth", "google", "login", "--client-id", "test-client", "--silent"],
            ctx).ConfigureAwait(true);

        Assert.Equal(CliExitCodes.Success, code);
        Assert.Contains("https://accounts.google.com/o/oauth2/v2/auth", stdout.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("Then run:", stdout.ToString(), StringComparison.Ordinal);
    }
}
