using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;

namespace MarkupToPlain.Core.Resources;

internal static class CoreStrings
{
    private const string ResourceBaseName = "MarkupToPlain.Core.Resources.CoreStrings";
    private static readonly ResourceManager Resources = new(ResourceBaseName, typeof(CoreStrings).Assembly);

    internal static string TextProfileNullOrWhitespace => GetString();
    internal static string UnsupportedTextProfile => GetString();
    internal static string IndentSizeOutOfRange => GetString();
    internal static string MaxInputBytesMustBePositive => GetString();
    internal static string MaxDepthMustBePositive => GetString();
    internal static string MaxNodesMustBePositive => GetString();
    internal static string TimeoutMustBePositive => GetString();
    internal static string MaxBytesMustBePositive => GetString();
    internal static string InputExceededMaxAllowedBytes => GetString();
    internal static string FormatIdentifierEmpty => GetString();
    internal static string SourceFormatIdentifierEmpty => GetString();
    internal static string TargetFormatIdentifierEmpty => GetString();
    internal static string NoReaderRegisteredForSource => GetString();
    internal static string NoWriterRegisteredForTarget => GetString();
    internal static string NoValidatorOrReaderRegistered => GetString();
    internal static string UnableToDetermineInputFormat => GetString();
    internal static string MediaTypeContentConflict => GetString();
    internal static string AmbiguousExtensionMatch => GetString();
    internal static string DetectedFormatDiffersFromExtension => GetString();
    internal static string DetectedFormatDiffersFromMediaType => GetString();
    internal static string InputStreamExceedsMaxBytes => GetString();
    internal static string InformationLossRejectedMessage => GetString();
    internal static string FormatDetectionTimedOut => GetString();
    internal static string DocumentDamaged => GetString();
    internal static string DocumentReadTimedOut => GetString();
    internal static string DocumentWriteTimedOut => GetString();
    internal static string LossWarningMessage => GetString();
    internal static string DocumentDepthExceeded => GetString();
    internal static string DocumentNodeCountExceeded => GetString();
    internal static string PlainTextDisplayName => GetString();
    internal static string PlainTextNotes => GetString();
    internal static string LossInlineEmphasisReason => GetString();
    internal static string LossTablesReason => GetString();
    internal static string LossImagesReason => GetString();
    internal static string FootnotesHeading => GetString();
    internal static string EndnotesHeading => GetString();
    internal static string DropBlockRequiresKind => GetString();
    internal static string ReplaceTextRequiresFind => GetString();
    internal static string UnsupportedTransformationOperation => GetString();
    internal static string ProfileRootMustBeObject => GetString();
    internal static string UnsupportedProfileSchemaVersion => GetString();
    internal static string InvalidProfileJson => GetString();
    internal static string PropertyMustBeObject => GetString();
    internal static string VariableMustBeString => GetString();
    internal static string PropertyRulesMustBeArray => GetString();
    internal static string RuleCountExceedsLimit => GetString();
    internal static string RuleEntryMustBeObject => GetString();
    internal static string RuleRequiresOperation => GetString();
    internal static string DropBlockRequiresParameterKind => GetString();
    internal static string ReplaceTextRequiresParameterFind => GetString();

    internal static string Format(string template, params object?[] args) =>
        string.Format(CultureInfo.CurrentCulture, template, args);

    private static string GetString([CallerMemberName] string name = "") =>
        Resources.GetString(name, CultureInfo.CurrentUICulture) ?? name;
}
