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

namespace MarkupToPlain.Formats.AsciiDoc;

/// <summary>Writes AsciiDoc as Asciidoctor reads it.</summary>
internal sealed partial class AsciiDocRenderer(Document document, ConversionOptions options) : MarkupRenderer(document, options)
{
    private readonly HashSet<string> _usedNotes = new(StringComparer.Ordinal);
    private int _shift;
    private int _depth;
    private bool _hasMath;

    public override string Render()
    {
        // The title of the document is the only heading of the first level that AsciiDoc accepts.
        var hasTitle = Content.OfType<HeadingNode>().Count(static h => h.Level == 1) == 1 && Content[0] is HeadingNode { Level: 1 };
        var title = Options.IncludeMetadata && !hasTitle ? Source.Metadata.Title : null;
        _shift = hasTitle ? 0 : 1;
        var body = Blocks(hasTitle ? [.. Content.Skip(1)] : Content);
        var header = new StringBuilder();
        if (hasTitle)
        {
            header.Append("= ").Append(Inlines(((HeadingNode)Content[0]).Inlines).ReplaceLineEndings(" ").Trim()).Append('\n');
        }
        else if (!string.IsNullOrWhiteSpace(title))
        {
            header.Append("= ").Append(Escape(title.Trim())).Append('\n');
        }

        if (Options.IncludeMetadata && !string.IsNullOrWhiteSpace(Source.Metadata.Author))
        {
            header.Append(":author: ").Append(Source.Metadata.Author.Trim()).Append('\n');
        }

        header.Append(_hasMath ? ":stem: latexmath\n" : string.Empty);
        return header.Length == 0 ? body : header.Append('\n').Append(body).ToString();
    }

    protected override bool HasOutline => true;

    protected override string? Separator(BlockNode previous, BlockNode next) => previous is ListNode && next is ListNode ? "\n\n//-\n\n" : null;

    protected override string Heading(int level, string text) => text.Length == 0 ? string.Empty : $"{new string('=', Math.Min(Math.Max(2, level + _shift), 6))} {text}";

    protected override string Paragraph(string text) => BlockStartPattern().IsMatch(text) ? "{empty}" + text : text;

    protected override string Quote(string text) => $"____\n{text}\n____";

    protected override string Code(CodeBlockNode code)
    {
        var fence = code.Code.Contains("----", StringComparison.Ordinal) ? "--------" : "----";
        return $"{(string.IsNullOrWhiteSpace(code.Language) ? string.Empty : $"[source,{code.Language}]\n")}{fence}\n{code.Code.ReplaceLineEndings("\n").TrimEnd('\n')}\n{fence}";
    }

    protected override string Rule() => "'''";

    protected override string List(ListNode list)
    {
        _depth++;
        var mark = new string(list.IsOrdered ? '.' : '*', _depth);
        var items = list.Items.Select(item => Item(item, mark)).ToArray();
        _depth--;
        var start = list.IsOrdered && list.StartNumber != 1 ? $"[start={list.StartNumber.ToString(CultureInfo.InvariantCulture)}]\n" : string.Empty;
        return start + string.Join('\n', items);
    }

    protected override string Table(TableNode table)
    {
        var rows = DocumentContent.ToGrid(table);
        var output = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(table.Caption))
        {
            output.Append('.').Append(Escape(table.Caption.Trim())).Append('\n');
        }

        var header = table.Rows[0].IsHeader || table.Rows[0].Cells.Any(static c => c.IsHeader) ? "%header," : string.Empty;
        output.Append(CultureInfo.InvariantCulture, $"[{header}cols=\"{rows[0].Count}*\"]\n|===\n");
        foreach (var row in rows)
        {
            foreach (var cell in row)
            {
                var isComplex = cell is not null && (cell.Blocks.Count > 1 || cell.Blocks.Any(static b => b is not ParagraphNode));
                var text = cell is null ? string.Empty : Blocks(cell.Blocks).Replace("|", "\\|", StringComparison.Ordinal);
                output.Append(isComplex ? "a|\n" : text.Length == 0 ? "|" : "| ").Append(text).Append('\n');
            }

            output.Append('\n');
        }

        return output.ToString().TrimEnd('\n') + "\n|===";
    }

    protected override string Escape(string text) => SpecialPattern().Replace(text.ReplaceLineEndings(" "), static m => string.Concat(m.Value.Select(static c => $"&#{(int)c};")));

    protected override string NoteReference(DocumentNotes.Note note)
    {
        var id = NonWordPattern().Replace(note.Label, "_");
        return _usedNotes.Add(note.Label)
            ? $"footnote:n{id}[{Blocks(note.Blocks, " ").ReplaceLineEndings(" ").Replace("]", "\\]", StringComparison.Ordinal)}]"
            : $"footnote:n{id}[]";
    }

    protected override string Strong(StrongNode strong) => $"**{Inlines(strong.Inlines)}**";

    protected override string Emphasis(EmphasisNode emphasis) => $"__{Inlines(emphasis.Inlines)}__";

    protected override string CodeSpan(string code) => $"``{Escape(code)}``";

    protected override string Link(string target, string text)
    {
        var prefix = target.Contains("://", StringComparison.Ordinal) || target.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) ? string.Empty : "link:";
        return $"{prefix}{target.Replace(" ", "%20", StringComparison.Ordinal)}[{(text == Escape(target) || text == target ? string.Empty : text.Replace("]", "\\]", StringComparison.Ordinal))}]";
    }

    protected override string Image(ImageNode image) => $"image:{image.Source.Replace(" ", "%20", StringComparison.Ordinal)}[\"{image.AlternativeText?.Replace("\"", "'", StringComparison.Ordinal)}\"]";

    protected override string Formula(string expression)
    {
        _hasMath = true;
        return $"stem:[{expression.Trim().Replace("]", "\\]", StringComparison.Ordinal)}]";
    }

    protected override string LineBreak() => " +\n";

    private string Item(ListItemNode item, string mark)
    {
        var box = item.IsChecked switch { true => "[x] ", false => "[ ] ", null => string.Empty };
        var output = new StringBuilder(mark).Append(' ').Append(box);
        var isFirst = true;
        foreach (var block in item.Children)
        {
            var text = Blocks([block]);
            if (isFirst && block is not ParagraphNode)
            {
                output.Append("{empty}");
            }

            output.Append(isFirst && block is ParagraphNode ? string.Empty : block is ListNode ? "\n" : "\n+\n").Append(text);
            isFirst = false;
        }

        return output.ToString();
    }

    /// <summary>Marks that would act as a pair, references, and attributes; loose characters stay as they are.</summary>
    [GeneratedRegex(@"[*_`#](?=\S(?:.*\S)?[*_`#])|(?<=[*_`#]\S*(?:.*\S)?)[*_`#]|[\^~](?=\S+[\^~])|<<|\{(?=[\w-]+\})|\[\[|\+(?=\S.*\+)|\w+::?(?=\S*\[)|&(?=#?\w+;)", RegexOptions.CultureInvariant)]
    private static partial Regex SpecialPattern();

    [GeneratedRegex(@"^(?:[*.\-]{1,6}\s|={1,6}\s|\d+\.\s|//|\[|\||'''|----|\.\w)", RegexOptions.CultureInvariant)]
    private static partial Regex BlockStartPattern();

    [GeneratedRegex(@"\W", RegexOptions.CultureInvariant)]
    private static partial Regex NonWordPattern();
}