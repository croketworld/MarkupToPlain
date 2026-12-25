using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using MarkupToPlain.Core.Documents.Inline;
using MarkupToPlain.Formats.Common;
using UglyToad.PdfPig.Content;

namespace MarkupToPlain.Formats.Pdf;

/// <summary>A word with its place on the page. The vertical axis grows upwards.</summary>
internal sealed record PdfWord(string Text, double Left, double Right, double Baseline, double Size, RunStyle Style)
{
    /// <summary>Creates the words of a group of letters, which is divided where a link starts or ends.</summary>
    public static IEnumerable<PdfWord> Create(Word word, IReadOnlyList<Hyperlink> links)
    {
        var start = 0;
        while (start < word.Letters.Count)
        {
            var link = FindLink(word.Letters[start], links);
            var end = start + 1;
            while (end < word.Letters.Count && FindLink(word.Letters[end], links) == link)
            {
                end++;
            }

            yield return Create([.. word.Letters.Skip(start).Take(end - start)], link);
            start = end;
        }
    }

    private static PdfWord Create(Letter[] letters, string? link)
    {
        var size = letters.Max(static l => l.PointSize);
        var baseline = letters.Where(l => l.PointSize > size * 0.85).Average(static l => l.StartBaseLine.Y);
        var font = letters[0].FontName ?? string.Empty;
        var isFixed = Array.Exists(FixedFonts, name => font.Contains(name, StringComparison.OrdinalIgnoreCase));
        return new PdfWord(
            ReadText(letters, size, baseline),
            letters.Min(static l => Math.Min(l.StartBaseLine.X, l.BoundingBox.Left)),
            letters.Max(static l => Math.Max(l.EndBaseLine.X, l.BoundingBox.Right)),
            baseline,
            size,
            new RunStyle(false, false, isFixed, link));
    }

    private static string? FindLink(Letter letter, IReadOnlyList<Hyperlink> links)
    {
        var x = (letter.StartBaseLine.X + letter.EndBaseLine.X) / 2;
        var y = letter.StartBaseLine.Y + (letter.PointSize * 0.25);
        var link = links.FirstOrDefault(l => x >= l.Bounds.Left && x <= l.Bounds.Right && y >= l.Bounds.Bottom && y <= l.Bounds.Top);
        return string.IsNullOrEmpty(link?.Uri) ? null : link.Uri;
    }
    private static readonly string[] FixedFonts = ["Courier", "Consolas", "Mono", "Menlo", "CascadiaCode", "FiraCode", "cmtt"];

    /// <summary>Joins the letters, writing small raised or lowered digits as such.</summary>
    private static string ReadText(Letter[] letters, double size, double baseline)
    {
        var output = new StringBuilder();
        var script = new StringBuilder();
        var side = 0;
        foreach (var letter in letters)
        {
            var offset = letter.StartBaseLine.Y - baseline;
            var current = letter.PointSize > size * 0.85 ? 0 : offset > size * 0.15 ? 1 : offset < size * -0.05 ? -1 : 0;
            if (current != side)
            {
                Flush();
                side = current;
            }

            (current == 0 ? output : script).Append(letter.Value);
        }

        Flush();
        return output.ToString().Normalize(NormalizationForm.FormC).Replace("ﬁ", "fi", StringComparison.Ordinal).Replace("ﬂ", "fl", StringComparison.Ordinal)
            .Replace("ﬀ", "ff", StringComparison.Ordinal).Replace("ﬃ", "ffi", StringComparison.Ordinal).Replace("ﬄ", "ffl", StringComparison.Ordinal);

        void Flush()
        {
            output.Append(side == 0 ? string.Empty : ScriptText.Convert(script.ToString(), side > 0));
            script.Clear();
        }
    }
}

/// <summary>The words that share a baseline, from left to right.</summary>
internal sealed partial class PdfLine
{
    public PdfLine(IEnumerable<PdfWord> words)
    {
        Words = [.. words.OrderBy(static w => w.Left)];
        Left = Words[0].Left;
        Right = Words.Max(static w => w.Right);
        Size = Words.GroupBy(static w => Math.Round(w.Size, 1)).MaxBy(static g => g.Sum(static w => w.Text.Length))!.Key;
        Baseline = Words.Where(w => w.Size >= Size * 0.85).Select(static w => w.Baseline).DefaultIfEmpty(Words[0].Baseline).Average();
        for (var i = 0; i < Words.Count; i++)
        {
            // The number of a note is a small word of its own, above the line.
            if (Words[i].Size < Size * 0.87 && Math.Abs(Words[i].Baseline - Baseline) > Size * 0.08)
            {
                Words[i] = Words[i] with { Text = ScriptText.Convert(Words[i].Text, Words[i].Baseline > Baseline) };
            }
        }

        HasMarker = MarkerPattern().IsMatch(Words[0].Text);    }

    public List<PdfWord> Words { get; }

    /// <summary>Gets whether the line starts with the bullet or number of a list.</summary>
    public bool HasMarker { get; }

    public double Left { get; }

    public double Right { get; }

    public double Baseline { get; }

    public double Size { get; }

    public bool IsCode => Words.TrueForAll(static w => w.Style.Code);

    public string Text => string.Join(' ', Words.Select(static w => w.Text));

    public static List<PdfLine> Group(IEnumerable<PdfWord> words)
    {
        var lines = new List<List<PdfWord>>();
        foreach (var word in words.OrderByDescending(static w => w.Baseline).ThenBy(static w => w.Left))
        {
            var line = lines.LastOrDefault();
            var tallest = line?.MaxBy(static w => w.Size);
            if (tallest is null || Math.Abs(tallest.Baseline - word.Baseline) > Math.Max(tallest.Size, word.Size) * 0.45)
            {
                lines.Add([word]);
            }
            else
            {
                line!.Add(word);
            }
        }

        return lines.ConvertAll(static l => new PdfLine(l));
    }

    /// <summary>The empty spaces wide enough to separate columns, with the margins at both ends.</summary>
    public List<(double Start, double End)> Gaps(double minimum)
    {
        var gaps = new List<(double, double)> { (double.NegativeInfinity, Left) };
        for (var i = HasMarker ? 2 : 1; i < Words.Count; i++)
        {
            if (Words[i].Left - Words[i - 1].Right >= minimum)
            {
                gaps.Add((Words[i - 1].Right, Words[i].Left));
            }
        }

        gaps.Add((Right, double.PositiveInfinity));
        return gaps;
    }

    [GeneratedRegex(@"^(?:[•●○◦▪■□‣⁃–\uF0B7\uF0A7]|(?<number>\d{1,3})[.)])(?=\s|$)", RegexOptions.CultureInvariant)]
    public static partial Regex MarkerPattern();

    public PdfLine? Slice(double start, double end)
    {
        var words = Words.Where(w => (w.Left + w.Right) / 2 >= start && (w.Left + w.Right) / 2 < end).ToArray();
        return words.Length == 0 ? null : new PdfLine(words);
    }

    public void AppendTo(StyledTextBuilder output)
    {
        for (var i = 0; i < Words.Count; i++)
        {
            // Marks, commas, and closing brackets set in another font arrive as words of their own.
            var isJoined = i == 0 || Words[i].Left - Words[i - 1].Right < Size * 0.12;
            var isSameLink = i > 0 && Words[i - 1].Style.Link == Words[i].Style.Link;
            output.Add(isJoined ? string.Empty : " ", isSameLink ? Words[i].Style : default);
            output.Add(Words[i].Text, Words[i].Style);
        }
    }

    /// <summary>Writes a line of code with the spaces that its position implies.</summary>
    public string ToCode(double left)
    {
        var width = Words.Sum(static w => w.Right - w.Left) / Math.Max(1, Words.Sum(static w => w.Text.Length));
        var output = new StringBuilder();
        foreach (var word in Words)
        {
            var column = (int)Math.Round((word.Left - left) / Math.Max(width, 0.1));
            output.Append(' ', Math.Clamp(column - output.Length, output.Length == 0 ? 0 : 1, 200)).Append(word.Text);
        }

        return output.ToString();
    }
}