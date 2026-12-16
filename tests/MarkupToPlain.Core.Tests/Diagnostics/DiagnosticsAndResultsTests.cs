using System;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Diagnostics;
using MarkupToPlain.Core.Formats;
using Xunit;

namespace MarkupToPlain.Core.Tests.Diagnostics;

/// <summary>Unit tests for diagnostics and conversion result contracts.</summary>
public sealed class DiagnosticsAndResultsTests
{
    /// <summary>Verifies valid diagnostic location creation and validation.</summary>
    [Fact]
    public static void DiagnosticLocationValidatesPositiveLineAndColumn()
    {
        var location = new DiagnosticLocation(4, 12, "sample.html");
        Assert.Equal(4, location.Line);
        Assert.Equal(12, location.Column);
        Assert.Equal("sample.html", location.SourceName);

        Assert.Throws<ArgumentOutOfRangeException>(() => new DiagnosticLocation(0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new DiagnosticLocation(1, 0));
    }

    /// <summary>Verifies diagnostic construction rejects blank codes and messages.</summary>
    [Fact]
    public static void DiagnosticRejectsBlankCodeOrMessage()
    {
        Assert.Throws<ArgumentException>(() => new Diagnostic(" ", DiagnosticSeverity.Error, "msg"));
        Assert.Throws<ArgumentException>(() => new Diagnostic(DiagnosticCodes.InvalidSyntax, DiagnosticSeverity.Error, " "));
    }

    /// <summary>Verifies conversion result status transitions based on diagnostics.</summary>
    [Fact]
    public static void ConversionResultReflectsWarningsAndErrors()
    {
        var html = new FormatIdentifier("html");
        var txt = new FormatIdentifier("txt");

        var clean = ConversionResult.Success("hello", html, txt);
        Assert.True(clean.Succeeded);
        Assert.Equal(ConversionStatus.Succeeded, clean.Status);

        var warned = ConversionResult.Success(
            "hello",
            html,
            txt,
            [new Diagnostic(DiagnosticCodes.InformationLossDetected, DiagnosticSeverity.InformationLoss, "Loss detected")]);
        Assert.True(warned.Succeeded);
        Assert.Equal(ConversionStatus.SucceededWithWarnings, warned.Status);

        var rejected = ConversionResult.Rejected(
            [new Diagnostic(DiagnosticCodes.InformationLossRejected, DiagnosticSeverity.Error, "Rejected")],
            new LossReport([new LossItem("Tables", "Linearized")]),
            html,
            txt);
        Assert.False(rejected.Succeeded);
        Assert.Equal(ConversionStatus.RejectedByPolicy, rejected.Status);
    }
}
