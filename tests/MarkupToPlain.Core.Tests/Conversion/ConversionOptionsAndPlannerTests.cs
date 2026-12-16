using System;
using System.Globalization;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Formats;
using MarkupToPlain.Core.Text;
using Xunit;

namespace MarkupToPlain.Core.Tests.Conversion;

/// <summary>Unit tests for conversion options validation and planner resolution.</summary>
public sealed class ConversionOptionsAndPlannerTests
{
    /// <summary>Verifies conversion options reject invalid bounds and unknown profiles.</summary>
    [Fact]
    public static void ConversionOptionsValidatesProfilesAndLimits()
    {
        var valid = new ConversionOptions { TextProfile = "accessible", IndentSize = 4 };
        valid.Validate();
        Assert.Equal(ConversionProfile.Accessible, valid.ResolveProfile());

        var badProfile = new ConversionOptions { TextProfile = "unknown" };
        Assert.Throws<InvalidOperationException>(() => badProfile.Validate());

        var badBytes = new ConversionOptions { MaxInputBytes = 0 };
        Assert.Throws<ArgumentOutOfRangeException>(() => badBytes.Validate());

        var badIndent = new ConversionOptions { IndentSize = 99 };
        Assert.Throws<ArgumentOutOfRangeException>(() => badIndent.Validate());
    }

    /// <summary>Verifies validation messages localize cleanly into English (GB) and Spanish (ES).</summary>
    [Fact]
    public static void ConversionOptionsLocalizesValidationErrorsInEnglishAndSpanish()
    {
        var prevUiCulture = CultureInfo.CurrentUICulture;
        var prevCulture = CultureInfo.CurrentCulture;
        try
        {
            var badProfile = new ConversionOptions { TextProfile = "unsupported" };

            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-GB");
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture;
            var enEx = Assert.Throws<InvalidOperationException>(() => badProfile.Validate());
            Assert.Contains("Unsupported TextProfile", enEx.Message, StringComparison.Ordinal);

            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("es-ES");
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture;
            var esEx = Assert.Throws<InvalidOperationException>(() => badProfile.Validate());
            Assert.Contains("no compatible", esEx.Message, StringComparison.Ordinal);
        }
        finally
        {
            CultureInfo.CurrentUICulture = prevUiCulture;
            CultureInfo.CurrentCulture = prevCulture;
        }
    }

    /// <summary>Verifies conversion planner reports missing readers or writers.</summary>
    [Fact]
    public static void ConversionPlannerReportsMissingFormats()
    {
        var registry = new FormatRegistry();
        registry.RegisterWriter(new PlainTextWriter());
        var planner = new ConversionPlanner(registry);

        var plan = planner.CreatePlan(new FormatIdentifier("html"), new FormatIdentifier("txt"), out var diagnostics);
        Assert.Null(plan);
        Assert.Single(diagnostics);
    }
}
