using System;
using System.IO;
using System.Threading.Tasks;
using MarkupToPlain.CLI.Commands;
using MarkupToPlain.Formats;
using Xunit;

namespace MarkupToPlain.CLI.Tests;

/// <summary>Checks that a PDF without selectable text is never reported as converted.</summary>
public sealed class CliScannedPdfTests : IDisposable
{
    private const string ScannedPdf = "%PDF-1.4\n1 0 obj << /Type /Page >> endobj\n";
    private const string TextPdf = "%PDF-1.4\n1 0 obj << /Type /Page >> endobj\n2 0 obj << /Length 36 >>\nstream\nBT\n(Hello PDF World) Tj\nET\nendstream\nendobj\n";

    private readonly string _folder = Directory.CreateTempSubdirectory("mtp-scan-").FullName;

    /// <summary>Verifies clean and convert fail, explain why and write no file.</summary>
    [Theory]
    [InlineData("clean", "txt")]
    [InlineData("convert", "html")]
    public async Task ScannedPdfFailsAndWritesNoFile(string command, string format)
    {
        var target = Path.Combine(_folder, "scan." + format);
        string[] conversion = [command, Write("scan.pdf", ScannedPdf), "--output", target];
        var (code, output, error) = await RunAsync(command == "clean" ? conversion : [.. conversion, "--to", format]).ConfigureAwait(true);

        Assert.Equal(CliExitCodes.RuntimeError, code);
        Assert.Contains("No selectable text", error, StringComparison.Ordinal);
        Assert.Empty(output);
        Assert.False(File.Exists(target));
    }

    /// <summary>Verifies an existing file survives a failed conversion with overwrite.</summary>
    [Fact]
    public async Task ScannedPdfKeepsTheExistingFile()
    {
        var target = Write("scan.txt", "before");
        var (code, _, _) = await RunAsync(["clean", Write("scan.pdf", ScannedPdf), "--output", target, "--overwrite"]).ConfigureAwait(true);

        Assert.Equal(CliExitCodes.RuntimeError, code);
        Assert.Equal("before", await File.ReadAllTextAsync(target).ConfigureAwait(true));
    }

    /// <summary>Verifies the JSON report says that the conversion failed.</summary>
    [Fact]
    public async Task ScannedPdfIsFailedInTheJsonReport()
    {
        var (code, output, _) = await RunAsync(["clean", Write("scan.pdf", ScannedPdf), "--output", "-", "--json"]).ConfigureAwait(true);

        Assert.Equal(CliExitCodes.RuntimeError, code);
        Assert.Contains("\"Failed\"", output, StringComparison.Ordinal);
        Assert.Contains("ScannedOrNonSelectablePdf", output, StringComparison.Ordinal);
    }

    /// <summary>Verifies the loss can still be accepted on purpose.</summary>
    [Fact]
    public async Task AllowPolicyStillWritesTheEmptyFile()
    {
        var target = Path.Combine(_folder, "scan.txt");
        var (code, _, _) = await RunAsync(["clean", Write("scan.pdf", ScannedPdf), "--output", target, "--loss-policy", "allow"]).ConfigureAwait(true);

        Assert.Equal(CliExitCodes.Success, code);
        Assert.True(File.Exists(target));
    }

    /// <summary>Verifies the other files of a folder are converted and the exit code reports the failure.</summary>
    [Fact]
    public async Task FolderConvertsTheRestAndReportsTheFailure()
    {
        var source = Directory.CreateDirectory(Path.Combine(_folder, "in")).FullName;
        var target = Path.Combine(_folder, "out");
        await File.WriteAllTextAsync(Path.Combine(source, "scan.pdf"), ScannedPdf).ConfigureAwait(true);
        await File.WriteAllTextAsync(Path.Combine(source, "text.pdf"), TextPdf).ConfigureAwait(true);
        var (code, _, _) = await RunAsync(["clean", source, "--output", target]).ConfigureAwait(true);

        Assert.Equal(CliExitCodes.RuntimeError, code);
        Assert.False(File.Exists(Path.Combine(target, "scan.txt")));
        Assert.Contains("Hello PDF World", await File.ReadAllTextAsync(Path.Combine(target, "text.txt")).ConfigureAwait(true), StringComparison.Ordinal);
    }

    /// <summary>Verifies a batch reports the failure and its reason, and writes no file.</summary>
    [Fact]
    public async Task BatchReportsTheScannedPdf()
    {
        Write("scan.pdf", ScannedPdf);
        var manifest = Write("list.json", """{ "version": "1.0", "items": [ { "input": "scan.pdf", "to": "txt", "output": "scan.txt" } ] }""");
        var (code, output, error) = await RunAsync(["batch", manifest]).ConfigureAwait(true);

        Assert.NotEqual(CliExitCodes.Success, code);
        Assert.Contains("No selectable text", output + error, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(_folder, "scan.txt")));
    }

    /// <inheritdoc />
    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static async Task<(int Code, string Output, string Error)> RunAsync(string[] arguments)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var context = new CliContext(FormatCatalog.CreateDefaultEngine(), TextReader.Null, output, error);
        var code = await CommandDispatcher.RunAsync([.. arguments, "--lang", "en-GB"], context).ConfigureAwait(true);
        return (code, output.ToString(), error.ToString());
    }

    private string Write(string name, string content)
    {
        var path = Path.Combine(_folder, name);
        File.WriteAllText(path, content);
        return path;
    }
}
