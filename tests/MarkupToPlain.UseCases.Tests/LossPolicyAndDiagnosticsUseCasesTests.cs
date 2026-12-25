using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Diagnostics;
using MarkupToPlain.Core.Formats;
using MarkupToPlain.Formats;
using Xunit;

namespace MarkupToPlain.UseCases.Tests;

/// <summary>Covers information-loss policies and diagnostic reporting use cases.</summary>
public sealed class LossPolicyAndDiagnosticsUseCasesTests
{
    private readonly DocumentConversionEngine _engine = FormatCatalog.CreateDefaultEngine();

    /// <summary>Verifies LossPolicy.Fail rejects lossy visual conversions with MTP0010.</summary>
    [Fact]
    public async Task LossPolicyFailRejectsLossyHtmlToPlainTextConversion()
    {
        const string html = "<p>Important <strong>highlighted</strong> notice.</p>";
        using var input = FormatInput.FromText(html, new FormatIdentifier("html"));
        var options = new ConversionOptions { LossPolicy = LossPolicy.Fail };

        var result = await _engine.ConvertAsync(input, new FormatIdentifier("txt"), options).ConfigureAwait(true);

        Assert.Equal(ConversionStatus.RejectedByPolicy, result.Status);
        Assert.False(result.Succeeded);
        Assert.True(result.LossReport.HasLoss);
        Assert.Contains(result.Diagnostics, static d => d.Code == DiagnosticCodes.InformationLossRejected);
    }

    /// <summary>Verifies LossPolicy.Warn succeeds with warnings and attaches detailed loss items.</summary>
    [Fact]
    public async Task LossPolicyWarnSucceedsWithInformationLossDiagnostics()
    {
        const string html = "<table><tr><th>Item</th></tr><tr><td>Row</td></tr></table>";
        using var input = FormatInput.FromText(html, new FormatIdentifier("html"));
        var options = new ConversionOptions { LossPolicy = LossPolicy.Warn };

        var result = await _engine.ConvertAsync(input, new FormatIdentifier("txt"), options).ConfigureAwait(true);

        Assert.Equal(ConversionStatus.SucceededWithWarnings, result.Status);
        Assert.True(result.Succeeded);
        Assert.True(result.LossReport.HasLoss);
        Assert.Contains(result.Diagnostics, static d => d.Code == DiagnosticCodes.InformationLossDetected);
    }

    /// <summary>Verifies LossPolicy.Allow suppresses information-loss warnings while still completing conversion.</summary>
    [Fact]
    public async Task LossPolicyAllowSuppressesLossWarnings()
    {
        const string html = "<p><strong>Bold</strong> and <em>italic</em></p>";
        using var input = FormatInput.FromText(html, new FormatIdentifier("html"));
        var options = new ConversionOptions { LossPolicy = LossPolicy.Allow };

        var result = await _engine.ConvertAsync(input, new FormatIdentifier("txt"), options).ConfigureAwait(true);

        Assert.Equal(ConversionStatus.Succeeded, result.Status);
        Assert.True(result.LossReport.HasLoss);
        Assert.DoesNotContain(result.Diagnostics, static d => d.Code == DiagnosticCodes.InformationLossDetected);
    }

    /// <summary>Verifies malformed JSON and unknown target formats return structured error diagnostics.</summary>
    [Fact]
    public async Task InvalidSyntaxAndUnsupportedTargetProduceStructuredErrors()
    {
        using var invalidJson = FormatInput.FromText("{ invalid json", new FormatIdentifier("json"));
        var syntaxIssues = await _engine.ValidateAsync(invalidJson).ConfigureAwait(true);
        Assert.Contains(syntaxIssues, static d => d.Code == DiagnosticCodes.InvalidSyntax && d.Severity == DiagnosticSeverity.Error);

        using var validMd = FormatInput.FromText("# Title", new FormatIdentifier("markdown"));
        var unsupported = await _engine.ConvertAsync(validMd, new FormatIdentifier("nonexistent-target")).ConfigureAwait(true);
        Assert.Equal(ConversionStatus.Failed, unsupported.Status);
        Assert.Contains(unsupported.Diagnostics, static d => d.Code == DiagnosticCodes.UnsupportedConversionPath);
    }
}
