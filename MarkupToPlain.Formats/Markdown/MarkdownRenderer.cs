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

namespace MarkupToPlain.Formats.Markdown;

/// <summary>Writes GitHub Flavored Markdown.</summary>
internal sealed partial class MarkdownRenderer(Document document, ConversionOptions options) : MarkupRenderer(document, options)
{
    public override string Render()
    {
        var parts = new List<string>();
        if (Options.IncludeMetadata && FrontMatter() is { Length: > 0 } metadata)
        {
            parts.Add(metadata);
        }

        parts.Add(Blocks(Content));
        parts.AddRange(Notes.All.Select(n => $"[^{n.Label}]: " + Blocks(n.Blocks).Replace("\n", "\n    ", StringComparison.Ordinal).TrimBlankLines()));
        return string.Join("\n\n", parts.Where(static p => p.Length > 0));
    }

    protected override string? Separator(BlockNode previous, BlockNode next) =>
        previous is ListNode first && next is ListNode second && first.IsOrdered == second.IsOrdered ? "\n\n<!-- -->\n\n" : null;

    protected override string Heading(int level, string text) => text.Length == 0 ? string.Empty : $"{new string('#', level)} {text}";

    protected override string Paragraph(string text) => BlockStartPattern().Replace(text, static m => m.Groups["number"].Success ? $"{m.Groups["number"].Value}\\{m.Groups["mark"].Value}" : $"\\{m.Value}");

    protected override string Quote(string text) => Prefix("> ", text);

    protected override string Code(CodeBlockNode code)
    {
        var fence = new string('`', Math.Max(3, LongestRun(code.Code) + 1));
        return $"{fence}{code.Language}\n{code.Code.ReplaceLineEndings("\n").TrimEnd('\n')}\n{fence}";
    }

    protected override string Rule() => "---";

    protected override string List(ListNode list)
    {
        var isTight = DocumentContent.IsTight(list);
        return string.Join(isTight ? "\n" : "\n\n", list.Items.Select((item, index) =>
        {
            var mark = list.IsOrdered ? $"{(list.StartNumber + index).ToString(CultureInfo.InvariantCulture)}. " : "- ";
            var box = item.IsChecked switch { true => "[x] ", false => "[ ] ", null => string.Empty };
            return Hang(mark, box + Blocks(item.Children, isTight ? "\n" : "\n\n")).TrimEnd();
        }));
    }

    protected override string Table(TableNode table)
    {
        var rows = DocumentContent.ToGrid(table);
        if (rows[0].Count == 0)
        {
            return string.Empty;
        }

        var output = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(table.Caption))
        {
            output.Append(Escape(table.Caption.Trim())).Append("\n\n");
        }

        for (var i = 0; i < rows.Count; i++)
        {
            output.Append("| ").AppendJoin(" | ", rows[i].Select(c => c is null ? string.Empty : Cell(c))).Append(" |\n");
            if (i == 0)
            {
                output.Append("| ").AppendJoin(" | ", rows[i].Select(static _ => "---")).Append(" |\n");
            }
        }

        return output.ToString().TrimEnd('\n');
    }

    protected override string Escape(string text) => SpecialPattern().Replace(text.ReplaceLineEndings(" "), static m => "\\" + m.Value);

    protected override string NoteReference(DocumentNotes.Note note) => $"[^{note.Label}]";

    protected override string Strong(StrongNode strong) => $"**{Inlines(strong.Inlines)}**";

    protected override string Emphasis(EmphasisNode emphasis) => $"*{Inlines(emphasis.Inlines)}*";

    protected override string CodeSpan(string code)
    {
        var mark = new string('`', LongestRun(code) + 1);
        var space = code.StartsWith('`', StringComparison.Ordinal) || code.EndsWith('`', StringComparison.Ordinal) ? " " : string.Empty;
        return string.Concat(mark, space, code.ReplaceLineEndings(" "), space, mark);
    }

    protected override string Link(string target, string text)
    {
        if (text.Length == 0 || text == target)
        {
            return target.Contains("://", StringComparison.Ordinal) ? $"<{target}>" : $"[{target}]({Target(target)})";
        }

        return $"[{text}]({Target(target)})";
    }

    protected override string Image(ImageNode image) => $"![{image.AlternativeText}]({Target(image.Source)}{(string.IsNullOrWhiteSpace(image.Title) ? string.Empty : $" \"{image.Title.Replace("\"", "\\\"", StringComparison.Ordinal)}\"")})";

    protected override string Formula(string expression) => $"${expression.Trim()}$";

    protected override string LineBreak() => "  \n";

    private string Cell(TableCellNode cell)
    {
        var text = string.Join("<br>", Array.ConvertAll([.. cell.Blocks], block => block switch
        {
            CodeBlockNode code => string.Join("<br>", code.Code.TrimEnd().Split('\n').Select(line => CodeSpan(line))),
            ListNode list => string.Join("<br>", Blocks([list]).Split('\n')),
            _ => Blocks([block]).Replace("  \n", "<br>", StringComparison.Ordinal).Replace('\n', ' ')
        }));
        return PipePattern().Replace(text, "\\|");
    }

    private static string Target(string target) => target.AsSpan().ContainsAny(" ()<>") ? $"<{target.Replace("<", "%3C", StringComparison.Ordinal).Replace(">", "%3E", StringComparison.Ordinal)}>" : target;

    private static int LongestRun(string text) => BackticksPattern().Matches(text).Select(static m => m.Length).DefaultIfEmpty(0).Max();

    private string FrontMatter()
    {
        var metadata = Source.Metadata;
        var lines = new[] { ("title", metadata.Title), ("author", metadata.Author), ("lang", metadata.Language), ("description", metadata.Description) }
            .Where(static e => !string.IsNullOrWhiteSpace(e.Item2))
            .Select(static e => $"{e.Item1}: \"{e.Item2!.ReplaceLineEndings(" ").Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal)}\"")
            .ToArray();
        return lines.Length == 0 ? string.Empty : $"---\n{string.Join('\n', lines)}\n---";
    }

    /// <summary>Characters that would become marks: not the ones inside words or alone between spaces.</summary>
    [GeneratedRegex(@"\\(?=[\\`*_{}\[\]()#+\-.!|<>~$])|`|\*(?!\s)|(?<=\S)\*|(?<!\w)_(?=\S)|(?<=\S)_(?!\w)|~~|<(?=[A-Za-z/!?])|&(?=#?\w+;)|\[(?=[^\]]*\](?:\(|\[|:))|(?<=^)\[(?=[ xX]\])", RegexOptions.CultureInvariant)]
    private static partial Regex SpecialPattern();

    [GeneratedRegex(@"^(?:#{1,6}(?=\s|$)|[-+](?=\s|$)|>|(?<number>\d{1,9})(?<mark>[.)])(?=\s|$)|(?:-{3,}|={3,}|_{3,})(?=\s*$))", RegexOptions.CultureInvariant)]
    private static partial Regex BlockStartPattern();

    [GeneratedRegex("`+", RegexOptions.CultureInvariant)]
    private static partial Regex BackticksPattern();

    [GeneratedRegex(@"(?<!\\)\|", RegexOptions.CultureInvariant)]
    private static partial Regex PipePattern();
}