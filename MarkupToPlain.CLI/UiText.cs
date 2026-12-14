using System.Globalization;
using System.Resources;

namespace MarkupToPlain.CLI;

internal static class UiText
{
    private static readonly ResourceManager Resources = new($"{typeof(UiText).Namespace}.UiStrings", typeof(UiText).Assembly);

    internal static string Help => GetString();
    internal static string Menu => GetString();
    internal static string OptionPrompt => GetString();
    internal static string PathPrompt => GetString();
    internal static string SuccessPrefix => GetString();
    internal static string SuccessSeparator => GetString();
    internal static string ErrorSeparator => GetString();

    private static string GetString([System.Runtime.CompilerServices.CallerMemberName] string name = "") =>
        Resources.GetString(name, CultureInfo.CurrentUICulture)!;
}
