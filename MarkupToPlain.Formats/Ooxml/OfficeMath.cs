using System;
using System.Linq;
using System.Xml.Linq;

namespace MarkupToPlain.Formats.Ooxml;

/// <summary>Writes an Office formula in one line, with the notation of LaTeX for powers and indexes.</summary>
internal static class OfficeMath
{
    public static string Linearize(XElement element) =>
        element.Name.LocalName switch
        {
            "t" => element.Value,
            "f" => $"{Wrap(Part(element, "num"))}/{Wrap(Part(element, "den"))}",
            "sSup" => $"{Part(element, "e")}^{Group(Part(element, "sup"))}",
            "sSub" => $"{Part(element, "e")}_{Group(Part(element, "sub"))}",
            "sSubSup" => $"{Part(element, "e")}_{Group(Part(element, "sub"))}^{Group(Part(element, "sup"))}",
            "rad" => Part(element, "deg") is { Length: > 0 } degree ? $"√[{degree}]({Part(element, "e")})" : $"√({Part(element, "e")})",
            "nary" => $"{Property(element, "naryPr", "chr") ?? "∫"}{Limit("_", Part(element, "sub"))}{Limit("^", Part(element, "sup"))} {Part(element, "e")}",
            "d" => string.Concat(Property(element, "dPr", "begChr") ?? "(", string.Join(Property(element, "dPr", "sepChr") ?? "|", Named(element, "e")), Property(element, "dPr", "endChr") ?? ")"),
            "m" => string.Concat("[", string.Join("; ", element.Elements().Where(static e => e.Name.LocalName == "mr").Select(static r => string.Join(", ", Named(r, "e")))), "]"),
            "func" => $"{Part(element, "fName")} {Part(element, "e")}",
            var name when name.EndsWith("Pr", StringComparison.Ordinal) => string.Empty,
            _ => string.Concat(element.Elements().Select(Linearize))
        };

    private static string[] Named(XElement element, string name) =>
        element.Elements().Where(e => e.Name.LocalName == name).Select(Linearize).ToArray();

    private static string Part(XElement element, string name) => string.Concat(Named(element, name));

    private static string? Property(XElement element, string holder, string name) =>
        element.Elements().FirstOrDefault(e => e.Name.LocalName == holder)?.Elements().FirstOrDefault(e => e.Name.LocalName == name)?
            .Attributes().FirstOrDefault(static a => a.Name.LocalName == "val")?.Value;

    private static string Limit(string mark, string value) => value.Length == 0 ? string.Empty : mark + Group(value);

    private static string Group(string value) => value.Length == 1 ? value : $"{{{value}}}";

    private static string Wrap(string value) => value.All(char.IsLetterOrDigit) ? value : $"({value})";
}