using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace MarkupToPlain.Formats.Ooxml.Spreadsheet;

/// <summary>Turns the stored number of a cell into what its number format says it is: a date, a time, or a percentage.</summary>
internal sealed partial class SpreadsheetFormats
{
    private const double LastSerialDate = 2958465.999999;

    private readonly List<string> _cellFormats = [];
    private readonly bool _uses1904;

    public SpreadsheetFormats(XElement? styles, bool uses1904)
    {
        _uses1904 = uses1904;
        var custom = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var format in styles?.Descendants().Where(static e => e.Name.LocalName == "numFmt") ?? [])
        {
            custom[format.Attribute("numFmtId")?.Value ?? string.Empty] = format.Attribute("formatCode")?.Value ?? string.Empty;
        }

        foreach (var cell in styles?.Elements().FirstOrDefault(static e => e.Name.LocalName == "cellXfs")?.Elements() ?? [])
        {
            var id = cell.Attribute("numFmtId")?.Value ?? "0";
            _cellFormats.Add(custom.TryGetValue(id, out var code) ? code : BuiltIn(id));
        }
    }

    public string Display(string raw, string? styleIndex)
    {
        if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
        {
            return raw;
        }

        var code = int.TryParse(styleIndex, NumberStyles.None, CultureInfo.InvariantCulture, out var index) && index < _cellFormats.Count ? _cellFormats[index] : string.Empty;
        var tokens = LiteralPattern().Replace(code.Split(';')[0], string.Empty);
        if (DateTokenPattern().IsMatch(tokens) && value is >= 0 and <= LastSerialDate)
        {
            return DisplayDate(value, tokens);
        }

        return tokens.Contains('%', StringComparison.Ordinal) ? Number(value * 100) + "%" : Number(value);
    }

    /// <summary>Excel keeps 15 significant digits; the file can carry the noise that comes after them.</summary>
    private static string Number(double value)
    {
        var text = value.ToString("G15", CultureInfo.InvariantCulture);
        return text.Contains('E', StringComparison.Ordinal) && Math.Abs(value) is > 1e-7 and < 1e21
            ? ((decimal)value).ToString(CultureInfo.InvariantCulture)
            : text;
    }

    private string DisplayDate(double value, string tokens)
    {
        var hasDate = tokens.Contains('y', StringComparison.OrdinalIgnoreCase) || tokens.Contains('d', StringComparison.OrdinalIgnoreCase);
        var hasTime = tokens.Contains('h', StringComparison.OrdinalIgnoreCase) || tokens.Contains('s', StringComparison.OrdinalIgnoreCase);
        var seconds = tokens.Contains('s', StringComparison.OrdinalIgnoreCase) ? ":ss" : string.Empty;
        if (hasTime && !hasDate)
        {
            var span = TimeSpan.FromSeconds(Math.Round(value * 86400));
            var hours = ((int)span.TotalHours).ToString("00", CultureInfo.InvariantCulture);
            return hours + span.ToString(seconds.Length > 0 ? @"\:mm\:ss" : @"\:mm", CultureInfo.InvariantCulture);
        }

        // Excel counts a 29 February 1900 that never existed.
        var start = _uses1904 ? new DateTime(1904, 1, 1) : value < 60 ? new DateTime(1899, 12, 31) : new DateTime(1899, 12, 30);
        var date = start.AddSeconds(Math.Round(Math.Min(value, LastSerialDate - (_uses1904 ? 1462 : 0)) * 86400));
        return date.ToString(hasTime ? "yyyy-MM-dd HH:mm" + seconds : "yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    private static string BuiltIn(string id) =>
        int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            ? number switch
            {
                9 or 10 => "0%",
                22 => "yyyy-mm-dd hh:mm",
                18 or 20 => "hh:mm",
                19 or 21 => "hh:mm:ss",
                45 or 47 => "mm:ss",
                46 => "h:mm:ss",
                >= 14 and <= 17 or >= 27 and <= 31 or >= 34 and <= 36 or >= 50 and <= 58 => "yyyy-mm-dd",
                32 or 33 => "hh:mm:ss",
                _ => string.Empty
            }
            : string.Empty;

    [GeneratedRegex(@"""[^""]*""|\\.|_.|\*.|\[(?![hms]+\])[^\]]*\]|General", RegexOptions.IgnoreCase)]
    private static partial Regex LiteralPattern();

    [GeneratedRegex("[ydhs]|m{1,5}", RegexOptions.IgnoreCase)]
    private static partial Regex DateTokenPattern();
}