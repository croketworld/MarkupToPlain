using System;
using System.Collections.Generic;
using System.Text;
using MarkupToPlain.Core.Documents.Inline;

namespace MarkupToPlain.Core.Text;

public sealed partial class PlainTextWriter
{
    /// <summary>Appends the text of a paragraph or heading, with spaces collapsed except in the verbatim profile.</summary>
    private static void AppendInlineText(StringBuilder builder, IReadOnlyList<InlineNode> inlines, PlainTextWriterOptions options)
    {
        var text = new StringBuilder();
        AppendInlines(text, inlines, options);
        if (options.Profile == PlainTextProfile.Verbatim)
        {
            builder.Append(text);
            return;
        }

        var lines = text.ToString().ReplaceLineEndings("\n").Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            lines[i] = InlineWhitespaceRegex().Replace(lines[i], " ").Trim();
        }

        builder.Append(string.Join('\n', lines));
    }

    private static void AppendInlines(StringBuilder builder, IReadOnlyList<InlineNode> inlines, PlainTextWriterOptions options)
    {
        for (var i = 0; i < inlines.Count; i++)
        {
            AppendInline(builder, inlines[i], options);
        }
    }

    private static void AppendInline(StringBuilder builder, InlineNode inline, PlainTextWriterOptions options)
    {
        if (inline is TextRunNode textRun)
        {
            AppendTextRun(builder, textRun.Text, options);
            return;
        }

        if (inline is EmphasisNode emphasis)
        {
            AppendInlines(builder, emphasis.Inlines, options);
            return;
        }

        if (inline is StrongNode strong)
        {
            AppendInlines(builder, strong.Inlines, options);
            return;
        }

        if (inline is CodeSpanNode codeSpan)
        {
            builder.Append(codeSpan.Code);
            return;
        }

        if (inline is LinkNode link)
        {
            AppendLink(builder, link, options);
            return;
        }

        if (inline is ImageNode image)
        {
            AppendImage(builder, image, options);
            return;
        }

        if (inline is InlineMathNode math)
        {
            builder.Append(math.Expression);
            return;
        }

        if (inline is LineBreakNode lineBreak)
        {
            builder.Append(lineBreak.IsHard || options.Profile == PlainTextProfile.Verbatim ? '\n' : ' ');
        }
    }

    /// <summary>Appends text; a run such as "[^1]" is the mark of a note and is written like the label of that note.</summary>
    private static void AppendTextRun(StringBuilder builder, string text, PlainTextWriterOptions options)
    {
        var isNoteMark = text.Length > 3 && text.StartsWith("[^", StringComparison.Ordinal) && text.IndexOf(']', StringComparison.Ordinal) == text.Length - 1;
        if (!isNoteMark || options.Profile == PlainTextProfile.Verbatim)
        {
            builder.Append(text);
            return;
        }

        if (options.IncludeFootnotes)
        {
            builder.Append('[').Append(text.AsSpan(2));
        }
    }

    private static void AppendLink(StringBuilder builder, LinkNode link, PlainTextWriterOptions options)
    {
        AppendInlines(builder, link.Inlines, options);
        if (!options.IncludeLinkTargets || string.IsNullOrWhiteSpace(link.Target) || link.Target.StartsWith('#', StringComparison.Ordinal))
        {
            return;
        }

        var labelText = ExtractPlainText(link.Inlines).Trim();
        if (!string.Equals(labelText, link.Target, StringComparison.Ordinal))
        {
            builder.Append(" (").Append(link.Target).Append(')');
        }
    }

    private static void AppendImage(StringBuilder builder, ImageNode image, PlainTextWriterOptions options)
    {
        if (!options.IncludeImageAlternatives || string.IsNullOrWhiteSpace(image.AlternativeText))
        {
            return;
        }

        builder.Append(options.Profile == PlainTextProfile.Accessible
            ? string.Concat("[Image: ", image.AlternativeText, "]")
            : image.AlternativeText);
    }

    private static string ExtractPlainText(IReadOnlyList<InlineNode> inlines)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < inlines.Count; i++)
        {
            AppendExtractedInlineText(sb, inlines[i]);
        }

        return sb.ToString();
    }

    private static void AppendExtractedInlineText(StringBuilder sb, InlineNode inline)
    {
        if (inline is TextRunNode text)
        {
            sb.Append(text.Text);
            return;
        }

        if (inline is EmphasisNode em)
        {
            sb.Append(ExtractPlainText(em.Inlines));
            return;
        }

        if (inline is StrongNode strong)
        {
            sb.Append(ExtractPlainText(strong.Inlines));
            return;
        }

        if (inline is CodeSpanNode code)
        {
            sb.Append(code.Code);
            return;
        }

        if (inline is LinkNode link)
        {
            sb.Append(ExtractPlainText(link.Inlines));
        }
    }
}
