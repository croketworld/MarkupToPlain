using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using MarkupToPlain.Core.Conversion;

namespace MarkupToPlain.CLI.Commands;

internal sealed partial class CliOptions
{
    internal const string CommandConvert = "CONVERT";
    internal const string CommandClean = "CLEAN";
    internal const string CommandInspect = "INSPECT";
    internal const string CommandValidate = "VALIDATE";
    internal const string CommandFormats = "FORMATS";
    internal const string CommandBatch = "BATCH";
    internal const string CommandAuth = "AUTH";

    internal const string SpanishEsCulture = "es-ES";
    internal const string EnglishGbCulture = "en-GB";

    private const string SpanishEsUpper = "ES-ES";
    private const string EnglishGbUpper = "EN-GB";
    private const string LossPolicyIgnoreUpper = "IGNORE";

    private const string OptionHelp = "--help";
    private const string OptionHelpShort = "-h";
    private const string OptionSilent = "--silent";
    private const string OptionJson = "--json";
    private const string OptionDryRun = "--dry-run";
    private const string OptionOverwrite = "--overwrite";

    private const string OptionFrom = "--from";
    private const string OptionTo = "--to";
    private const string OptionOutput = "--output";
    private const string OptionOutputShort = "-o";
    private const string OptionProfile = "--profile";
    private const string OptionLossPolicy = "--loss-policy";
    private const string OptionEncoding = "--encoding";
    private const string OptionLanguage = "--lang";
    private const string OptionLanguageLong = "--language";
    private const string OptionInclude = "--include";
    private const string OptionExclude = "--exclude";
    private const string OptionFormatOptions = "--format-options";

    private const string StandardInputToken = "-";
    private const char OptionPrefixChar = '-';
    private const char PairSeparatorChar = ';';
    private const char KeyValueSeparatorChar = '=';
    private const int FlagIndexIncrement = 1;
    private const int OptionPairIncrement = 2;
    private const int InitialArgIndex = 0;

    public string Command { get; init; } = string.Empty;

    public IReadOnlyList<string> SubCommandArgs { get; init; } = Array.Empty<string>();

    public IReadOnlyList<string> Inputs { get; init; } = Array.Empty<string>();

    public string? FromFormat { get; init; }

    public string? ToFormat { get; init; }

    public string? Output { get; init; }

    public string TextProfile { get; init; } = nameof(ConversionProfile.Readable);

    public LossPolicy LossPolicy { get; init; } = LossPolicy.Warn;

    public Encoding Encoding { get; init; } = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    public string? Language { get; init; }

    public IReadOnlyDictionary<string, string> FormatOptions { get; init; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<string> Includes { get; init; } = Array.Empty<string>();

    public IReadOnlyList<string> Excludes { get; init; } = Array.Empty<string>();

    public bool Overwrite { get; init; }

    public bool DryRun { get; init; }

    public bool Json { get; init; }

    public bool Silent { get; init; }

    public bool ShowHelp { get; init; }

    public bool IsLegacyInvocation { get; init; }

    public ConversionOptions ToConversionOptions() =>
        new()
        {
            LossPolicy = LossPolicy,
            TextProfile = TextProfile,
            DefaultEncoding = Encoding,
            FormatOptions = FormatOptions
        };

    public static bool TryParse(string[] args, out CliOptions parsed, out string? errorMessage)
    {
        ArgumentNullException.ThrowIfNull(args);
        errorMessage = null;

        if (!TryExtractLanguageOverride(args, out var cultureName, out errorMessage))
        {
            parsed = new CliOptions();
            return false;
        }

        var previousUiCulture = CultureInfo.CurrentUICulture;
        var previousCulture = CultureInfo.CurrentCulture;
        try
        {
            ApplyCultureIfSpecified(cultureName);
            return TryParseCore(args, cultureName, out parsed, out errorMessage);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previousUiCulture;
            CultureInfo.CurrentCulture = previousCulture;
        }
    }

    internal static void ApplyCultureIfSpecified(string? cultureName)
    {
        if (string.IsNullOrWhiteSpace(cultureName))
        {
            return;
        }

        var culture = CultureInfo.GetCultureInfo(cultureName);
        CultureInfo.CurrentUICulture = culture;
        CultureInfo.CurrentCulture = culture;
    }

    internal static bool TryParseLossPolicy(string raw, out LossPolicy policy)
    {
        var normalized = raw.Trim().ToUpperInvariant();
        if (string.Equals(normalized, LossPolicyIgnoreUpper, StringComparison.Ordinal))
        {
            policy = LossPolicy.Allow;
            return true;
        }

        var values = Enum.GetValues<LossPolicy>();
        var matchIndex = Array.FindIndex(
            values,
            value => string.Equals(value.ToString().ToUpperInvariant(), normalized, StringComparison.Ordinal));
        if (matchIndex >= 0)
        {
            policy = values[matchIndex];
            return true;
        }

        policy = LossPolicy.Warn;
        return false;
    }

    internal static bool TryNormalizeLanguage(string raw, out string? normalizedCulture)
    {
        var upper = raw.Trim().ToUpperInvariant();
        if (string.Equals(upper, SpanishEsUpper, StringComparison.Ordinal))
        {
            normalizedCulture = SpanishEsCulture;
            return true;
        }

        if (string.Equals(upper, EnglishGbUpper, StringComparison.Ordinal))
        {
            normalizedCulture = EnglishGbCulture;
            return true;
        }

        normalizedCulture = null;
        return false;
    }
}
