using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace MarkupToPlain.Core;

/// <summary>Cleans supported markup and structured text formats into plain text.</summary>
public sealed partial class MarkupTextCleaner : ITextCleaner
{
    private const string HtmlExtension = ".HTML";
    private const string HtmExtension = ".HTM";
    private const string XmlExtension = ".XML";
    private const string SvgExtension = ".SVG";
    private const string JsonExtension = ".JSON";
    private const string MarkdownExtension = ".MD";
    private const string LongMarkdownExtension = ".MARKDOWN";
    private const string RtfExtension = ".RTF";
    private const string CsvExtension = ".CSV";
    private const string TsvExtension = ".TSV";
    private const string YamlExtension = ".YAML";
    private const string YmlExtension = ".YML";
    private const string Empty = "";
    private const string Space = " ";
    private const string FirstCaptureGroup = "$1";
    private const string CarriageReturnLineFeed = "\r\n";
    private const string LineFeed = "\n";
    private const char CarriageReturn = '\r';
    private const char LineFeedCharacter = '\n';

    /// <summary>Cleans content according to its file extension.</summary>
    /// <param name="content">Source content to clean.</param>
    /// <param name="extension">File extension identifying the content format.</param>
    /// <returns>The cleaned text.</returns>
    public string Clean(string content, string extension)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(extension);
        return extension.ToUpperInvariant() switch
        {
            HtmlExtension or HtmExtension => CleanHtml(content),
            XmlExtension or SvgExtension => CleanXml(content),
            JsonExtension => CleanJson(content),
            MarkdownExtension or LongMarkdownExtension => CleanMarkdown(content),
            RtfExtension => CleanRtf(content),
            CsvExtension or TsvExtension => Normalize(content.Replace(',', ' ').Replace('\t', ' ')),
            YamlExtension or YmlExtension => Normalize(YamlDashRegex().Replace(content, Empty)),
            _ => content
        };
    }

    private static string CleanHtml(string input)
    {
        var noCode = HtmlCodeRegex().Replace(input, Space);
        var breaks = HtmlBreakRegex().Replace(noCode, Environment.NewLine);
        return Normalize(WebUtility.HtmlDecode(HtmlTagRegex().Replace(breaks, Space)));
    }

    private static string CleanXml(string input)
    {
        var xml = XDocument.Parse(input);
        return Normalize(string.Join(Environment.NewLine, xml.DescendantNodes().OfType<XText>().Select(node => node.Value)));
    }

    private static string CleanJson(string input)
    {
        using var doc = JsonDocument.Parse(input);
        var values = new List<string>();
        Visit(doc.RootElement, values);
        return Normalize(string.Join(Environment.NewLine, values));
    }

    private static void Visit(JsonElement element, ICollection<string> values)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            VisitObject(element, values);
            return;
        }

        if (element.ValueKind == JsonValueKind.Array)
        {
            VisitArray(element, values);
            return;
        }

        if (element.ValueKind is JsonValueKind.String or JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False)
        {
            values.Add(element.ToString());
        }
    }

    private static void VisitObject(JsonElement element, ICollection<string> values)
    {
        foreach (var property in element.EnumerateObject())
        {
            values.Add(property.Name);
            Visit(property.Value, values);
        }
    }

    private static void VisitArray(JsonElement element, ICollection<string> values)
    {
        foreach (var item in element.EnumerateArray())
        {
            Visit(item, values);
        }
    }

    private static string CleanMarkdown(string input)
    {
        var text = MarkdownFenceRegex().Replace(input, match => match.Value.Replace("```", Empty, StringComparison.Ordinal));
        text = MarkdownImageRegex().Replace(text, FirstCaptureGroup);
        text = MarkdownLinkRegex().Replace(text, FirstCaptureGroup);
        text = MarkdownHeadingRegex().Replace(text, Empty);
        text = MarkdownFormattingRegex().Replace(text, Empty);
        text = MarkdownQuoteRegex().Replace(text, Empty);
        return Normalize(text);
    }

    private static string CleanRtf(string input)
    {
        var text = RtfHexRegex().Replace(input, Space);
        text = RtfParagraphRegex().Replace(text, Environment.NewLine);
        text = RtfControlWordRegex().Replace(text, Space);
        return Normalize(RtfBraceRegex().Replace(text, Space));
    }

    private static string Normalize(string input)
    {
        var lines = input.Replace(CarriageReturnLineFeed, LineFeed, StringComparison.Ordinal).Replace(CarriageReturn, LineFeedCharacter).Split(LineFeedCharacter)
            .Select(line => LineWhitespaceRegex().Replace(line, Space).Trim());
        return MultipleBlankLinesRegex().Replace(string.Join(Environment.NewLine, lines), Environment.NewLine + Environment.NewLine).Trim();
    }

    [GeneratedRegex(@"^\s*-\s*", RegexOptions.Multiline)]
    private static partial Regex YamlDashRegex();

    [GeneratedRegex(@"<(?:script)\b[^>]*>.*?</script\s*>|<(?:style)\b[^>]*>.*?</style\s*>|<(?:noscript)\b[^>]*>.*?</noscript\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex HtmlCodeRegex();

    [GeneratedRegex(@"</(p|div|h[1-6]|li|br|tr|section|article)\s*>", RegexOptions.IgnoreCase)]
    private static partial Regex HtmlBreakRegex();

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex HtmlTagRegex();

    [GeneratedRegex(@"```[\s\S]*?```")]
    private static partial Regex MarkdownFenceRegex();

    [GeneratedRegex(@"!\[([^\]]*)\]\([^)]+\)")]
    private static partial Regex MarkdownImageRegex();

    [GeneratedRegex(@"\[([^\]]+)\]\([^)]+\)")]
    private static partial Regex MarkdownLinkRegex();

    [GeneratedRegex(@"^\s{0,3}#{1,6}\s*", RegexOptions.Multiline)]
    private static partial Regex MarkdownHeadingRegex();

    [GeneratedRegex(@"[*_~`]")]
    private static partial Regex MarkdownFormattingRegex();

    [GeneratedRegex(@"^\s*>\s?", RegexOptions.Multiline)]
    private static partial Regex MarkdownQuoteRegex();

    [GeneratedRegex(@"\\'[0-9a-fA-F]{2}")]
    private static partial Regex RtfHexRegex();

    [GeneratedRegex(@"\\(par|line)\b ?", RegexOptions.IgnoreCase)]
    private static partial Regex RtfParagraphRegex();

    [GeneratedRegex(@"\\[a-zA-Z]+-?\d* ?")]
    private static partial Regex RtfControlWordRegex();

    [GeneratedRegex(@"[{}]")]
    private static partial Regex RtfBraceRegex();

    [GeneratedRegex(@"[ \t]+")]
    private static partial Regex LineWhitespaceRegex();

    [GeneratedRegex(@"(\r?\n){3,}")]
    private static partial Regex MultipleBlankLinesRegex();
}

