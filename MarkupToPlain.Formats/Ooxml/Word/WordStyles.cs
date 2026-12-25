using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace MarkupToPlain.Formats.Ooxml.Word;

/// <summary>What a paragraph is, according to its style.</summary>
internal enum WordParagraphKind
{
    Normal,
    Quote,
    Code
}

/// <summary>Reads styles.xml and numbering.xml.</summary>
internal sealed partial class WordStyles
{
    private readonly Dictionary<string, XElement> _styles;
    private readonly Dictionary<string, XElement> _numbers;
    private readonly Dictionary<string, XElement> _abstractNumbers;
    private readonly Dictionary<string, int?[]> _counters = new(StringComparer.Ordinal);

    public WordStyles(XElement? styles, XElement? numbering)
    {
        _styles = Index(styles, "style", "styleId");
        _numbers = Index(numbering, "num", "numId");
        _abstractNumbers = Index(numbering, "abstractNum", "abstractNumId");
    }

    public static XElement? Child(XElement? element, string name) => element?.Elements().FirstOrDefault(e => e.Name.LocalName == name);

    public static string? Value(XElement? element, string attribute = "val") =>
        element?.Attributes().FirstOrDefault(a => a.Name.LocalName == attribute)?.Value;

    /// <summary>Reads an on/off property, which is on when it is present without a value.</summary>
    public static bool? Flag(XElement? properties, string name) =>
        Child(properties, name) is { } element ? Value(element) is not ("0" or "false" or "off" or "none") : null;

    /// <summary>Returns the heading level of a paragraph, or null when it is not a heading.</summary>
    public int? HeadingLevel(XElement? properties)
    {
        if (ParseLevel(Value(Child(properties, "outlineLvl"))) is { } direct)
        {
            return direct;
        }

        var id = Value(Child(properties, "pStyle"));
        foreach (var style in Chain(id))
        {
            var name = Value(Child(style, "name")) ?? string.Empty;
            if (HeadingNamePattern().Match(name) is { Success: true } match)
            {
                return Math.Min(match.Groups["level"].Value[0] - '0', 6);
            }

            if (name.Equals("Title", StringComparison.OrdinalIgnoreCase))
            {
                return 1;
            }

            if (ParseLevel(Value(Child(Child(style, "pPr"), "outlineLvl"))) is { } level)
            {
                return level;
            }
        }

        if (id is null || _styles.ContainsKey(id))
        {
            return null;
        }

        return id.Equals("Title", StringComparison.OrdinalIgnoreCase) ? 1
            : HeadingIdPattern().Match(id) is { Success: true } byId ? Math.Min(byId.Groups["level"].Value[0] - '0', 6) : null;
    }

    public WordParagraphKind Kind(XElement? properties)
    {
        var name = StyleName(Value(Child(properties, "pStyle"))).ToUpperInvariant();
        return name is "QUOTE" or "INTENSE QUOTE" or "BLOCK TEXT" or "QUOTATIONS" or "INTENSEQUOTE" or "BLOCKTEXT" ? WordParagraphKind.Quote
            : name is "SOURCE CODE" or "SOURCECODE" or "HTML PREFORMATTED" or "PREFORMATTED TEXT" or "CODE" or "MACRO TEXT" ? WordParagraphKind.Code
            : WordParagraphKind.Normal;
    }

    public bool IsCode(XElement? runProperties) =>
        StyleName(Value(Child(runProperties, "rStyle"))).ToUpperInvariant() is "VERBATIM CHAR" or "VERBATIMCHAR" or "HTML CODE" or "SOURCE TEXT" or "HTML KEYBOARD" or "HTML SAMPLE";

    /// <summary>Resolves a toggle such as bold: the run decides, and then its character style.</summary>
    public bool IsOn(XElement? runProperties, string name)
    {
        if (Flag(runProperties, name) is { } direct)
        {
            return direct;
        }

        return Chain(Value(Child(runProperties, "rStyle"))).Select(s => Flag(Child(s, "rPr"), name)).FirstOrDefault(static f => f is not null) ?? false;
    }

    /// <summary>Returns the list place of a paragraph, advancing its counter, or null when it is not in a list.</summary>
    public (int Level, bool Ordered, int Number, bool IsContinuation)? ListPlace(XElement? properties)
    {
        var numbering = Child(properties, "numPr");
        var styleNumbering = Chain(Value(Child(properties, "pStyle"))).Select(static s => Child(Child(s, "pPr"), "numPr")).FirstOrDefault(static n => n is not null);
        var numberId = Value(Child(numbering, "numId")) ?? Value(Child(styleNumbering, "numId"));
        if (numberId is null or "0")
        {
            return null;
        }

        var level = ParseNumber(Value(Child(numbering, "ilvl")) ?? Value(Child(styleNumbering, "ilvl"))) ?? 0;
        level = Math.Clamp(level, 0, 8);
        var definition = FindLevel(numberId, level, out var start);
        var format = Value(Child(definition, "numFmt")) ?? "bullet";
        if (format == "none")
        {
            return null;
        }

        var isBullet = format == "bullet";
        if (isBullet && definition is not null && string.IsNullOrWhiteSpace(Value(Child(definition, "lvlText"))) && Child(definition, "lvlPicBulletId") is null)
        {
            return (level + 1, false, 1, true);
        }

        return (level + 1, !isBullet, Advance(numberId, level, start), false);
    }

    private int Advance(string numberId, int level, int start)
    {
        if (!_counters.TryGetValue(numberId, out var counters))
        {
            counters = new int?[9];
            _counters[numberId] = counters;
        }

        var number = counters[level] is { } current ? current + 1 : start;
        counters[level] = number;
        Array.Clear(counters, level + 1, counters.Length - level - 1);
        return number;
    }

    private XElement? FindLevel(string numberId, int level, out int start)
    {
        start = 1;
        if (!_numbers.TryGetValue(numberId, out var number))
        {
            return null;
        }

        var wanted = level.ToString(CultureInfo.InvariantCulture);
        var overriding = number.Elements().FirstOrDefault(e => e.Name.LocalName == "lvlOverride" && Value(e, "ilvl") == wanted);
        _abstractNumbers.TryGetValue(Value(Child(number, "abstractNumId")) ?? string.Empty, out var definition);
        var found = Child(overriding, "lvl") ?? definition?.Elements().FirstOrDefault(e => e.Name.LocalName == "lvl" && Value(e, "ilvl") == wanted);
        start = ParseNumber(Value(Child(overriding, "startOverride")) ?? Value(Child(found, "start"))) ?? 1;
        return found;
    }

    private string StyleName(string? id) =>
        id is null ? string.Empty : _styles.TryGetValue(id, out var style) ? Value(Child(style, "name")) ?? id : id;

    private IEnumerable<XElement> Chain(string? id)
    {
        for (var i = 0; i < 20 && id is not null && _styles.TryGetValue(id, out var style); i++)
        {
            yield return style;
            id = Value(Child(style, "basedOn"));
        }
    }

    private static int? ParseNumber(string? value) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null;

    private static int? ParseLevel(string? outline) => ParseNumber(outline) is { } level and < 9 ? Math.Min(level + 1, 6) : null;

    private static Dictionary<string, XElement> Index(XElement? root, string element, string key)
    {
        var map = new Dictionary<string, XElement>(StringComparer.Ordinal);
        foreach (var item in root?.Elements().Where(e => e.Name.LocalName == element) ?? [])
        {
            if (Value(item, key) is { } id)
            {
                map[id] = item;
            }
        }

        return map;
    }

    [GeneratedRegex(@"^heading (?<level>[1-9])$", RegexOptions.IgnoreCase)]
    private static partial Regex HeadingNamePattern();

    [GeneratedRegex(@"^(?:heading|t[íi]?tulo|titre|[üu]?berschrift|titolo|kop|nag[łl]wek)[ _]?(?<level>[1-9])$", RegexOptions.IgnoreCase)]
    private static partial Regex HeadingIdPattern();
}