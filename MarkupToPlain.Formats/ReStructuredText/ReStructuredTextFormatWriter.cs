using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;
using MarkupToPlain.Core.Formats;

namespace MarkupToPlain.Formats.ReStructuredText;

/// <summary>Serializes an intermediate <see cref="Document"/> into reStructuredText.</summary>
public sealed class ReStructuredTextFormatWriter : IFormatWriter
{
    private static readonly char[] HeadingChars = ['=', '-', '~', '^', '"', '+'];

    /// <inheritdoc />
    public FormatDescriptor Descriptor => ReStructuredTextFormatReader.RstDescriptor;

    /// <inheritdoc />
    public LossReport EstimateLoss(Document document, ConversionOptions options)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(options);
        return LossReport.Empty;
    }

    /// <inheritdoc />
    public async Task<FormatWriteResult> WriteAsync(
        Document document,
        FormatOutput output,
        ConversionOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();

        var sb = new StringBuilder();
        WriteBlocks(sb, document.Blocks);
        var rendered = sb.ToString().TrimEnd();
        var bytes = output.Encoding.GetBytes(rendered);
        await output.Stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
        return new FormatWriteResult(true, rendered);
    }

    private static void WriteBlocks(StringBuilder sb, IReadOnlyList<BlockNode> blocks)
    {
        for (var i = 0; i < blocks.Count; i++)
        {
            WriteBlock(sb, blocks[i]);
            AppendBlockSeparatorIfNeeded(sb, i, blocks.Count);
        }
    }

    private static void AppendBlockSeparatorIfNeeded(StringBuilder sb, int index, int totalCount)
    {
        if (index < totalCount - 1)
        {
            sb.AppendLine();
        }
    }

    private static void WriteBlock(StringBuilder sb, BlockNode block)
    {
        switch (block)
        {
            case SectionNode section:
                WriteSection(sb, section);
                break;
            case HeadingNode heading:
                WriteHeading(sb, heading);
                break;
            case ParagraphNode paragraph:
                sb.AppendLine(RenderInlinesToString(paragraph.Inlines));
                break;
            case CodeBlockNode code:
                WriteCodeBlock(sb, code);
                break;
            case ListNode list:
                WriteList(sb, list);
                break;
            case ThematicBreakNode:
                sb.AppendLine("----");
                break;
        }
    }

    private static void WriteSection(StringBuilder sb, SectionNode section)
    {
        AppendSectionTitleIfPresent(sb, section.Title);
        WriteBlocks(sb, section.Children);
    }

    private static void AppendSectionTitleIfPresent(StringBuilder sb, string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return;
        }

        sb.AppendLine(title);
        sb.Append('-', title.Length).AppendLine();
        sb.AppendLine();
    }

    private static void WriteHeading(StringBuilder sb, HeadingNode heading)
    {
        var hText = RenderInlinesToString(heading.Inlines);
        var marker = HeadingChars[Math.Clamp(heading.Level - 1, 0, HeadingChars.Length - 1)];
        sb.AppendLine(hText);
        sb.Append(marker, Math.Max(3, hText.Length)).AppendLine();
    }

    private static void WriteCodeBlock(StringBuilder sb, CodeBlockNode code)
    {
        sb.Append(".. code-block:: ").AppendLine(code.Language ?? "text");
        sb.AppendLine();
        var codeLines = code.Code.ReplaceLineEndings("\n").TrimEnd('\n').Split('\n');
        for (var i = 0; i < codeLines.Length; i++)
        {
            sb.Append("   ").AppendLine(codeLines[i]);
        }
    }

    private static void WriteList(StringBuilder sb, ListNode list)
    {
        for (var i = 0; i < list.Items.Count; i++)
        {
            var itemSb = new StringBuilder();
            WriteBlocks(itemSb, list.Items[i].Children);
            var prefix = list.IsOrdered
                ? string.Concat((list.StartNumber + i).ToString(CultureInfo.InvariantCulture), ". ")
                : "- ";
            sb.Append(prefix).AppendLine(itemSb.ToString().Trim());
        }
    }

    private static string RenderInlinesToString(IReadOnlyList<InlineNode> inlines)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < inlines.Count; i++)
        {
            AppendInline(sb, inlines[i]);
        }

        return sb.ToString();
    }

    private static void AppendInline(StringBuilder sb, InlineNode inline)
    {
        switch (inline)
        {
            case TextRunNode text:
                sb.Append(text.Text);
                break;
            case EmphasisNode em:
                sb.Append('*').Append(RenderInlinesToString(em.Inlines)).Append('*');
                break;
            case StrongNode strong:
                sb.Append("**").Append(RenderInlinesToString(strong.Inlines)).Append("**");
                break;
            case CodeSpanNode code:
                sb.Append("``").Append(code.Code).Append("``");
                break;
            case LinkNode link:
                sb.Append('`').Append(RenderInlinesToString(link.Inlines)).Append(" <").Append(link.Target).Append(">`_");
                break;
            case InlineMathNode math:
                sb.Append(math.Expression);
                break;
            case LineBreakNode:
                sb.Append(' ');
                break;
        }
    }
}
