using System;
using System.Linq;
using System.Xml.Linq;

namespace MarkupToPlain.Formats.Common;

/// <summary>Writes a MathML formula in one line, with the notation of LaTeX for powers and indexes.</summary>
internal static class MathMlText
{
    public static string Read(XElement math)
    {
        var source = math.Descendants().FirstOrDefault(static e =>
            e.Name.LocalName == "annotation" && e.Attribute("encoding")?.Value.Contains("tex", StringComparison.OrdinalIgnoreCase) == true);
        var text = source?.Value ?? Linearize(math);
        return string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    private static string Linearize(XElement element) =>
        element.Name.LocalName switch
        {
            "mi" or "mn" or "mtext" or "ms" => element.Value.Trim(),
            "mo" => Operator(element.Value.Trim()),
            "msup" or "mover" => $"{Part(element, 0)}^{Group(Part(element, 1))}",
            "msub" or "munder" => $"{Part(element, 0)}_{Group(Part(element, 1))}",
            "msubsup" or "munderover" => $"{Part(element, 0)}_{Group(Part(element, 1))}^{Group(Part(element, 2))}",
            "mfrac" => $"{Wrap(Part(element, 0))}/{Wrap(Part(element, 1))}",
            "msqrt" => $"√({Children(element)})",
            "mroot" => $"√[{Part(element, 1)}]({Part(element, 0)})",
            "mfenced" => $"{element.Attribute("open")?.Value ?? "("}{string.Join(", ", element.Elements().Select(Linearize))}{element.Attribute("close")?.Value ?? ")"}",
            "mtable" => $"[{string.Join("; ", element.Elements().Select(Linearize))}]",
            "mtr" => string.Join(", ", element.Elements().Select(Linearize)),
            "mspace" => " ",
            "annotation" or "annotation-xml" or "mphantom" => string.Empty,
            _ => Children(element)
        };

    private static string Operator(string value) => value is "=" or "+" or "-" or "−" or "<" or ">" or "≤" or "≥" or "≠" or "≈" or "→" ? $" {value} " : value;

    private static string Children(XElement element) => string.Concat(element.Elements().Select(Linearize));

    private static string Part(XElement element, int index) => element.Elements().ElementAtOrDefault(index) is { } child ? Linearize(child) : string.Empty;

    private static string Group(string value) => value.Length == 1 ? value : $"{{{value.Trim()}}}";

    private static string Wrap(string value) => value.All(char.IsLetterOrDigit) ? value : $"({value.Trim()})";
}