using System;
using System.Collections.Generic;
using System.Linq;
using MarkupToPlain.Core.Conversion;

namespace MarkupToPlain.CLI.Commands;

/// <summary>Explains which parts of a document are not in the result. A lost style is not told, because the text is still there.</summary>
internal static class OmittedContent
{
    /// <summary>Gets a line for each part that is missing.</summary>
    public static IEnumerable<string> Describe(LossReport losses)
    {
        ArgumentNullException.ThrowIfNull(losses);
        return losses.Items.Select(static loss => Text(loss.Feature) is { } text ? UiText.Format(text, loss.Occurrences) : null).OfType<string>();
    }

    private static string? Text(string feature) => feature switch
    {
        "OutsideFirstTable" => UiText.OmittedOutsideFirstTable,
        "TextOutsideTables" => UiText.OmittedTextOutsideTables,
        "HiddenSheets" => UiText.OmittedHiddenSheets,
        "HiddenSlides" => UiText.OmittedHiddenSlides,
        "HiddenText" => UiText.OmittedHiddenText,
        "SpeakerNotes" => UiText.OmittedSpeakerNotes,
        "FormulasWithoutValue" => UiText.OmittedFormulas,
        _ => null
    };
}
