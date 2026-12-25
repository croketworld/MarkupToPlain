using System;
using System.Linq;

namespace MarkupToPlain.Formats.Common;

/// <summary>Writes superscript and subscript digits with their Unicode characters, so that 10² does not become 102.</summary>
internal static class ScriptText
{
    private const string Plain = "0123456789+-=()";
    private const string Raised = "⁰¹²³⁴⁵⁶⁷⁸⁹⁺⁻⁼⁽⁾";
    private const string Lowered = "₀₁₂₃₄₅₆₇₈₉₊₋₌₍₎";

    public static string Convert(string text, bool isRaised)
    {
        var trimmed = text.Trim().Replace('−', '-');
        if (trimmed.Length == 0 || !trimmed.All(static c => Plain.Contains(c, StringComparison.Ordinal)))
        {
            return text;
        }

        var target = isRaised ? Raised : Lowered;
        return string.Concat(trimmed.Select(c => target[Plain.IndexOf(c, StringComparison.Ordinal)]));
    }
}