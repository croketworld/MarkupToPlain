using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;

namespace MarkupToPlain.CLI;

internal static class UiText
{
    private const string ResourceSuffix = ".UiStrings";
    private static readonly ResourceManager Resources = new(string.Concat(typeof(UiText).Namespace, ResourceSuffix), typeof(UiText).Assembly);

    internal static string Help => GetString();
    internal static string Menu => GetString();
    internal static string OptionPrompt => GetString();
    internal static string PathPrompt => GetString();
    internal static string SuccessPrefix => GetString();
    internal static string SuccessSeparator => GetString();
    internal static string ErrorSeparator => GetString();
    internal static string UnknownCommandError => GetString();
    internal static string InvalidLossPolicyError => GetString();
    internal static string UnsupportedEncodingError => GetString();
    internal static string UnsupportedLanguageError => GetString();
    internal static string MissingOptionValueError => GetString();
    internal static string NoMatchingInputsError => GetString();
    internal static string OutputCollisionError => GetString();
    internal static string InputNotFoundError => GetString();
    internal static string DryRunLine => GetString();
    internal static string InspectRequiresInputError => GetString();
    internal static string InspectInputLine => GetString();
    internal static string InspectFormatLine => GetString();
    internal static string InspectUnknownFormat => GetString();
    internal static string InspectTitleLine => GetString();
    internal static string InspectMetricsLine => GetString();
    internal static string ValidateRequiresInputError => GetString();
    internal static string ValidateStatusValid => GetString();
    internal static string ValidateStatusInvalid => GetString();
    internal static string BatchUsageError => GetString();
    internal static string BatchConversionFailed => GetString();
    internal static string BatchOutputExistsError => GetString();
    internal static string BatchManifestNotFound => GetString();
    internal static string BatchInvalidManifestJson => GetString();
    internal static string BatchNullManifest => GetString();
    internal static string BatchUnsupportedVersion => GetString();
    internal static string BatchInvalidMaxConcurrency => GetString();
    internal static string BatchEmptyItems => GetString();
    internal static string BatchItemToRequired => GetString();
    internal static string BatchItemInputRequired => GetString();
    internal static string BatchItemInputNotFound => GetString();
    internal static string BatchItemOutputRequired => GetString();
    internal static string BatchItemDuplicateOutput => GetString();
    internal static string GoogleAuthUsageError => GetString();
    internal static string UnknownGoogleAuthActionError => GetString();
    internal static string GoogleStatusNotAuthenticated => GetString();
    internal static string GoogleStatusAuthenticated => GetString();
    internal static string GoogleCredentialsRevoked => GetString();
    internal static string MissingGoogleClientIdError => GetString();
    internal static string GoogleAuthenticatedSuccess => GetString();
    internal static string GoogleOpenAuthUrlPrompt => GetString();
    internal static string GoogleThenRunInstruction => GetString();

    internal static string Format(string template, params object?[] args) =>
        string.Format(CultureInfo.CurrentCulture, template, args);

    private static string GetString([CallerMemberName] string name = "") =>
        Resources.GetString(name, CultureInfo.CurrentUICulture) ?? name;
}
