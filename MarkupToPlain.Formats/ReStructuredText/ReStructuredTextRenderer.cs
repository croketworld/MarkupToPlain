using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;
using MarkupToPlain.Formats.Common;

namespace MarkupToPlain.Formats.ReStructuredText;

/// <summary>Writes reStructuredText as Docutils reads it.</summary>
internal sealed partial class ReStructuredTextRenderer(Document document, ConversionOptions options) : MarkupRenderer(document, options)
{
    private const string Adornments = "=-~^\"'";
    private const char Joint = '\uE000';

    private readonly List<string> _images = [];

    public override string Render()
    {
        var parts = new List<string> { Blocks(Content) };
        parts.AddRange(Notes.All.Select(n => Hang($".. [{Reference(n)}] ", Blocks(n.Blocks)).Replace("\n" + new string(' ', Reference(n).Length + 6), "\n   ", StringComparison.Ordinal)));
        if (_images.Count > 0)
        {
            parts.Add(string.Join('\n', _images));
        }

        return Join(string.Join("\n\n", parts.Where(static p => p.Length > 0)));
    }

    protected override bool HasOutline => true;

    protected override string? Separator(BlockNode previous, BlockNode next) => previous is ListNode && next is ListNode or BlockQuoteNode ? "\n\n..\n\n" : null;

    protected override string Heading(int level, string text)
    {
        if (text.Length == 0)
        {
            return string.Empty;
        }

        var mark = Adornments[Math.Clamp(level - 1, 0, Adornments.Length - 1)];
        return $"{text}\n{new string(mark, Math.Max(3, Join(text).Length + 1))}";
    }

    protected override string Paragraph(string text) =>
        text.Contains('\n', StringComparison.Ordinal) ? string.Join('\n', text.Split('\n').Select(static l => "| " + l))
        : BlockStartPattern().IsMatch(text) ? "\\" + text : text;

    protected override string Quote(string text) => Prefix("    ", text);

    protected override string Code(CodeBlockNode code) =>
        $"{(string.IsNullOrWhiteSpace(code.Language) ? "::" : $".. code-block:: {code.Language}")}\n\n{Prefix("    ", code.Code.ReplaceLineEndings("\n").TrimEnd('\n'))}";

    protected override string Rule() => "----------";

    protected override string List(ListNode list)
    {
        var isTight = list.Items.All(static i => i.Children.Count <= 1);
        return string.Join(isTight ? "\n" : "\n\n", list.Items.Select((item, index) =>
        {
            var mark = list.IsOrdered ? $"{(list.StartNumber + index).ToString(CultureInfo.InvariantCulture)}. " : "- ";
            var box = item.IsChecked switch { true => "[x] ", false => "[ ] ", null => string.Empty };
            return Hang(mark, box + Blocks(item.Children)).TrimEnd();
        }));
    }

    protected override string Table(TableNode table)
    {
        var rows = DocumentContent.ToGrid(table);
        var headers = table.Rows.TakeWhile(static r => r.IsHeader || (r.Cells.Count > 0 && r.Cells.All(static c => c.IsHeader))).Count();
        var output = new StringBuilder(".. list-table::");
        output.Append(string.IsNullOrWhiteSpace(table.Caption) ? string.Empty : " " + Escape(table.Caption.Trim())).Append('\n');
        if (headers > 0 && headers < rows.Count)
        {
            output.Append(CultureInfo.InvariantCulture, $"   :header-rows: {headers}\n");
        }

        foreach (var row in rows)
        {
            for (var i = 0; i < row.Count; i++)
            {
                output.Append(i == 0 ? "\n   * " : "\n     ").Append(Hang("- ", row[i] is { } cell ? Blocks(cell.Blocks) : string.Empty).Replace("\n", "\n     ", StringComparison.Ordinal).TrimEnd());
            }
        }

        return output.ToString().TrimBlankLines();
    }

    protected override string Escape(string text) => SpecialPattern().Replace(text.ReplaceLineEndings(" "), static m => "\\" + m.Value);

    protected override string NoteReference(DocumentNotes.Note note) => $"{Joint}[{Reference(note)}]_{Joint}";

    protected override string Strong(StrongNode strong) => Mark("**", strong);

    protected override string Emphasis(EmphasisNode emphasis) => Mark("*", emphasis);

    protected override string CodeSpan(string code) => string.IsNullOrWhiteSpace(code) ? code
        : code.Contains("``", StringComparison.Ordinal) ? $"{Joint}:literal:`{code.ReplaceLineEndings(" ").Trim().Replace("\\", "\\\\", StringComparison.Ordinal).Replace("`", "\\`", StringComparison.Ordinal)}`{Joint}"
        : $"{Joint}``{code.ReplaceLineEndings(" ").Trim()}``{Joint}";

    protected override string Link(string target, string text)
    {
        var plain = NestedMarkPattern().Replace(text.Replace(Joint.ToString(), string.Empty, StringComparison.Ordinal), string.Empty);
        return plain.Length == 0 || plain == target
            ? $"{Joint}{(target.Contains("://", StringComparison.Ordinal) ? target : $"`<{target}>`__")}{Joint}"
            : $"{Joint}`{plain.Replace("<", "\\<", StringComparison.Ordinal)} <{target}>`__{Joint}";
    }

    protected override string Image(ImageNode image)
    {
        var name = $"image{(_images.Count + 1).ToString(CultureInfo.InvariantCulture)}";
        _images.Add($".. |{name}| image:: {image.Source}{(string.IsNullOrWhiteSpace(image.AlternativeText) ? string.Empty : $"\n   :alt: {image.AlternativeText.ReplaceLineEndings(" ")}")}");
        return $"{Joint}|{name}|{Joint}";
    }

    protected override string Formula(string expression) => $"{Joint}:math:`{expression.Trim()}`{Joint}";

    protected override string LineBreak() => "\n";

    private static string Reference(DocumentNotes.Note note) => note.Label.All(char.IsAsciiDigit) ? note.Label : "#" + SimpleNamePattern().Replace(note.Label, "-").Trim('-');

    /// <summary>Marks cannot contain other marks: links and code win, and bold wins over italics.</summary>
    private string Mark(string mark, InlineNode node)
    {
        var children = node is StrongNode strong ? strong.Inlines : ((EmphasisNode)node).Inlines;
        if (children.Any(static i => i is LinkNode or CodeSpanNode or ImageNode or InlineMathNode or LineBreakNode))
        {
            return Inlines(children);
        }

        var text = string.Concat(children.Select(i => i is TextRunNode ? Inline(i) : CodeParagraph.PlainText(i)));
        return string.IsNullOrWhiteSpace(text) || text.Contains(Joint, StringComparison.Ordinal) ? text : $"{Joint}{mark}{text.Trim()}{mark}{Joint}";
    }

    /// <summary>A mark next to a letter needs an escaped space between them.</summary>
    private static string Join(string text)
    {
        var output = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] != Joint)
            {
                output.Append(text[i]);
                continue;
            }

            var next = i + 1 < text.Length ? text[i + 1] : '\n';
            var last = output.Length > 0 ? output[^1] : '\n';
            var isStart = next is '*' or '`' or '[' or '|' or ':' or 'h' && !(last is '*' or '`' or '_' or '|');
            var other = isStart ? last : next == Joint && i + 2 < text.Length ? text[i + 2] : next;
            if (!char.IsWhiteSpace(other) && !(isStart ? "'\"([{<-/:«¿¡“‘—" : "'\")]}>-/:.,;!?\\»”’—…").Contains(other, StringComparison.Ordinal))
            {
                output.Append("\\ ");
            }
        }

        return output.ToString();
    }

    [GeneratedRegex(@"\\|\*(?=\S)|(?<=\S)\*|`|(?<=\w)_(?!\w)|\|(?=\S)", RegexOptions.CultureInvariant)]
    private static partial Regex SpecialPattern();

    [GeneratedRegex(@"^(?:[-+•]\s|\d+[.)]\s|\.\.(?:\s|$)|::|>>>|:\w+:|([=\-~^""'`#*+])\1{3,}\s*$)", RegexOptions.CultureInvariant)]
    private static partial Regex BlockStartPattern();

    [GeneratedRegex(@"\*\*?|``", RegexOptions.CultureInvariant)]
    private static partial Regex NestedMarkPattern();

    [GeneratedRegex("[^A-Za-z0-9]+", RegexOptions.CultureInvariant)]
    private static partial Regex SimpleNamePattern();
}