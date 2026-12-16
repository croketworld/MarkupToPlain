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

namespace MarkupToPlain.Formats.Rtf;

/// <summary>Serializes an intermediate <see cref="Document"/> into basic RTF 1.x.</summary>
public sealed class RtfFormatWriter : IFormatWriter
{
    /// <inheritdoc />
    public FormatDescriptor Descriptor => RtfFormatReader.RtfDescriptor;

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
        sb.AppendLine(@"{\rtf1\ansi\deff0");
        WriteBlocks(sb, document.Blocks);
        sb.Append('}');

        var rtf = sb.ToString();
        var bytes = output.Encoding.GetBytes(rtf);
        await output.Stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
        return new FormatWriteResult(true, rtf);
    }

    private static void WriteBlocks(StringBuilder sb, IReadOnlyList<BlockNode> blocks)
    {
        for (var i = 0; i < blocks.Count; i++)
        {
            WriteBlock(sb, blocks[i]);
        }
    }

    private static void WriteBlock(StringBuilder sb, BlockNode block)
    {
        switch (block)
        {
            case SectionNode section:
                WriteBlocks(sb, section.Children);
                break;
            case HeadingNode heading:
                sb.Append(@"\pard\b ");
                WriteInlines(sb, heading.Inlines);
                sb.AppendLine(@"\b0\par");
                break;
            case ParagraphNode paragraph:
                sb.Append(@"\pard ");
                WriteInlines(sb, paragraph.Inlines);
                sb.AppendLine(@"\par");
                break;
            case BlockQuoteNode quote:
                WriteBlocks(sb, quote.Children);
                break;
            case CodeBlockNode code:
                sb.Append(@"\pard ").Append(EscapeRtf(code.Code)).AppendLine(@"\par");
                break;
            case ListNode list:
                WriteList(sb, list);
                break;
        }
    }

    private static void WriteList(StringBuilder sb, ListNode list)
    {
        for (var j = 0; j < list.Items.Count; j++)
        {
            sb.Append(@"\pard - ");
            WriteBlocks(sb, list.Items[j].Children);
        }
    }

    private static void WriteInlines(StringBuilder sb, IReadOnlyList<InlineNode> inlines)
    {
        for (var i = 0; i < inlines.Count; i++)
        {
            WriteInline(sb, inlines[i]);
        }
    }

    private static void WriteInline(StringBuilder sb, InlineNode inline)
    {
        switch (inline)
        {
            case TextRunNode text:
                sb.Append(EscapeRtf(text.Text));
                break;
            case EmphasisNode em:
                sb.Append(@"{\i ");
                WriteInlines(sb, em.Inlines);
                sb.Append('}');
                break;
            case StrongNode strong:
                sb.Append(@"{\b ");
                WriteInlines(sb, strong.Inlines);
                sb.Append('}');
                break;
            case CodeSpanNode code:
                sb.Append(EscapeRtf(code.Code));
                break;
            case LinkNode link:
                WriteInlines(sb, link.Inlines);
                break;
            case LineBreakNode:
                sb.Append(@"\line ");
                break;
        }
    }

    private static string EscapeRtf(string text)
    {
        var sb = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            AppendEscapedChar(sb, text[i]);
        }

        return sb.ToString();
    }

    private static void AppendEscapedChar(StringBuilder sb, char ch)
    {
        if (ch is '\\' or '{' or '}')
        {
            sb.Append('\\').Append(ch);
            return;
        }

        if (ch > 127)
        {
            sb.Append(@"\u").Append(((int)ch).ToString(CultureInfo.InvariantCulture)).Append('?');
            return;
        }

        sb.Append(ch);
    }
}
