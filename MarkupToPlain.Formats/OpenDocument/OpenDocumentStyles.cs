using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;
using MarkupToPlain.Formats.Common;

namespace MarkupToPlain.Formats.OpenDocument;

/// <summary>Answers what the named styles of an OpenDocument file mean for its text.</summary>
internal sealed class OpenDocumentStyles
{
    private readonly Dictionary<string, XElement> _styles = new(StringComparer.Ordinal);
    private readonly Dictionary<string, XElement> _lists = new(StringComparer.Ordinal);

    public OpenDocumentStyles(XElement? shared, XElement content)
    {
        // The styles of the content go last because they win over the shared ones with the same name.
        foreach (var root in new[] { shared, content }.OfType<XElement>())
        {
            foreach (var style in root.Descendants().Where(static e => e.Name.LocalName is "style" or "list-style"))
            {
                var name = Value(style, "name") ?? string.Empty;
                if (style.Name.LocalName == "list-style")
                {
                    _lists[name] = style;
                }
                else
                {
                    _styles[string.Concat(Value(style, "family"), ":", name)] = style;
                }
            }
        }
    }

    public static string? Value(XElement? element, string name) =>
        element?.Attributes().FirstOrDefault(a => a.Name.LocalName == name && !a.IsNamespaceDeclaration)?.Value;

    public RunStyle Apply(RunStyle current, string? styleName)
    {
        var weight = Find(styleName, "text", "text-properties", "font-weight");
        var slant = Find(styleName, "text", "text-properties", "font-style");
        return current with
        {
            Bold = weight is null ? current.Bold : weight is "bold" or "600" or "700" or "800" or "900",
            Italic = slant is null ? current.Italic : slant is "italic" or "oblique",
            Code = current.Code || IsNamed(styleName, "text", "Source_20_Text", "Source_Text", "Teletype", "User_20_Entry")
        };
    }

    /// <summary>Returns 1 for superscript, -1 for subscript, and 0 for text on the line.</summary>
    public int Script(string? styleName)
    {
        var position = Find(styleName, "text", "text-properties", "text-position");
        return position is null || position.StartsWith("0%", StringComparison.Ordinal) ? 0
            : position.StartsWith("sub", StringComparison.Ordinal) || position.StartsWith('-', StringComparison.Ordinal) ? -1 : 1;
    }

    public bool IsHidden(string? styleName) => Find(styleName, "text", "text-properties", "display") == "none";

    public bool IsHiddenTable(string? styleName) => Find(styleName, "table", "table-properties", "display") == "false";

    public bool IsParagraph(string? styleName, params ReadOnlySpan<string> names) => IsNamed(styleName, "paragraph", names);

    /// <summary>Returns whether a list level has numbers, or null when it shows no mark at all.</summary>
    public (bool? Ordered, int Start) ListLevel(string? styleName, int level)
    {
        if (styleName is null || !_lists.TryGetValue(styleName, out var list))
        {
            return (false, 1);
        }

        var wanted = level.ToString(CultureInfo.InvariantCulture);
        var definition = list.Elements().FirstOrDefault(e => Value(e, "level") == wanted);
        if (definition is null)
        {
            return (false, 1);
        }

        if (definition.Name.LocalName != "list-level-style-number")
        {
            return (Value(definition, "bullet-char") is { } mark && string.IsNullOrWhiteSpace(mark) ? null : false, 1);
        }

        var start = int.TryParse(Value(definition, "start-value"), NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : 1;
        return (string.IsNullOrEmpty(Value(definition, "num-format")) ? null : true, start);
    }

    private bool IsNamed(string? styleName, string family, params ReadOnlySpan<string> names)
    {
        for (var i = 0; i < 20 && styleName is not null; i++)
        {
            if (names.Contains(styleName))
            {
                return true;
            }

            styleName = _styles.TryGetValue(string.Concat(family, ":", styleName), out var style) ? Value(style, "parent-style-name") : null;
        }

        return false;
    }

    private string? Find(string? styleName, string family, string group, string property)
    {
        for (var i = 0; i < 20 && styleName is not null && _styles.TryGetValue(string.Concat(family, ":", styleName), out var style); i++)
        {
            if (Value(style.Elements().FirstOrDefault(e => e.Name.LocalName == group), property) is { } value)
            {
                return value;
            }

            styleName = Value(style, "parent-style-name");
        }

        return null;
    }
}