using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Diagnostics;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;
using MarkupToPlain.Core.Formats;
using UglyToad.PdfPig;
using UglyToad.PdfPig.AcroForms;
using UglyToad.PdfPig.AcroForms.Fields;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.DocumentLayoutAnalysis.WordExtractor;
using UglyToad.PdfPig.Exceptions;

namespace MarkupToPlain.Formats.Pdf;

/// <summary>Reads the text of PDF files and reports the scanned pages, which have none. JavaScript is never executed.</summary>
public sealed partial class PdfDocumentReader : IFormatReader
{
    /// <summary>Gets the canonical descriptor for PDF.</summary>
    public static FormatDescriptor PdfDescriptor { get; } = new(
        new FormatIdentifier("pdf"),
        "PDF",
        FormatStatus.Partial,
        FormatCapabilities.Read | FormatCapabilities.Clean,
        [".pdf"],
        ["application/pdf"],
        "PDF 1.x / 2.0",
        "Reads the selectable text and rebuilds columns, paragraphs, lists, and tables from its position. Scanned pages are reported because they need OCR.");

    /// <inheritdoc />
    public FormatDescriptor Descriptor => PdfDescriptor;

    /// <inheritdoc />
    public async Task<FormatReadResult> ReadAsync(
        FormatInput input,
        ConversionOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();

        var rawMemory = await input.ReadBoundedBytesAsync(options.MaxInputBytes, cancellationToken).ConfigureAwait(false);
        var diagnostics = new List<Diagnostic>();
        var losses = new List<LossItem>();

        if (!HasPdfHeader(rawMemory.Span))
        {
            diagnostics.Add(new Diagnostic(
                DiagnosticCodes.InvalidSyntax,
                DiagnosticSeverity.Error,
                "Input does not begin with a valid %PDF- header."));
            return new FormatReadResult(null, diagnostics);
        }

        var bytes = rawMemory.ToArray();
        ReportJavaScript(bytes, diagnostics, losses);
        List<BlockNode> blocks = [];
        var metadata = new DocumentMetadata(sourceFormat: PdfDescriptor.Id);
        var emptyPages = 1;
        try
        {
            using var pdf = PdfDocument.Open(bytes, new ParsingOptions { UseLenientParsing = true, SkipMissingFonts = true });
            metadata = new DocumentMetadata(Clean(pdf.Information.Title), Clean(pdf.Information.Author), sourceFormat: PdfDescriptor.Id);
            blocks = ReadPages(pdf, losses, out emptyPages, cancellationToken);
        }
        catch (PdfDocumentEncryptedException)
        {
            diagnostics.Add(new Diagnostic(DiagnosticCodes.InvalidSyntax, DiagnosticSeverity.Error, "The PDF file is protected with a password."));
            return new FormatReadResult(null, diagnostics);
        }
        catch (Exception error) when (error is not OperationCanceledException and not OutOfMemoryException)
        {
            // Damaged files make the library fail in many ways; the text that can still be found is worth having.
            diagnostics.Add(new Diagnostic(DiagnosticCodes.InformationLossDetected, DiagnosticSeverity.Warning, "The PDF file is damaged; only the text that could be recovered is shown."));
        }

        if (blocks.Count == 0)
        {
            blocks = PdfTextScanner.Scan(bytes, Encoding.Latin1.GetString(bytes), cancellationToken);
            emptyPages = blocks.Count > 0 ? 0 : Math.Max(1, emptyPages);
        }

        if (emptyPages > 0)
        {
            losses.Add(new LossItem("ScannedOrNonSelectablePdf", "Pages without selectable text, usually scanned images.", emptyPages));
            diagnostics.Add(new Diagnostic(
                DiagnosticCodes.InformationLossDetected,
                DiagnosticSeverity.Warning,
                blocks.Count == 0
                    ? "No selectable text found in PDF. Scanned PDFs require an external OCR pipeline."
                    : $"{emptyPages} page(s) have no selectable text. Scanned pages require an external OCR pipeline."));
        }

        return new FormatReadResult(new Document(blocks, metadata), diagnostics, losses);
    }

    private static bool HasPdfHeader(ReadOnlySpan<byte> bytes) => bytes.StartsWith("%PDF-"u8);

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static void ReportJavaScript(byte[] bytes, List<Diagnostic> diagnostics, List<LossItem> losses)
    {
        if (!JavaScriptPattern().IsMatch(Encoding.Latin1.GetString(bytes)))
        {
            return;
        }

        diagnostics.Add(new Diagnostic(
            DiagnosticCodes.ActiveContentIgnored,
            DiagnosticSeverity.Info,
            "Ignored PDF JavaScript actions; PDF active content is never executed."));
        losses.Add(new LossItem("PdfJavaScript", "Embedded PDF JavaScript actions are ignored.", 1));
    }

    private static List<BlockNode> ReadPages(PdfDocument pdf, List<LossItem> losses, out int emptyPages, CancellationToken cancellationToken)
    {
        emptyPages = 0;
        var pages = new List<List<PdfLine>>();
        var widths = new List<double>();
        foreach (var page in pdf.GetPages())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var lines = ReadLines(page);
            pages.Add(lines);
            widths.Add(page.Width);
            emptyPages += lines.Count == 0 && page.NumberOfImages > 0 ? 1 : 0;
        }

        var repeated = RemoveRepeatedLines(pages);
        if (repeated > 0)
        {
            losses.Add(new LossItem("PageHeadersAndFooters", "Lines repeated at the edge of every page, such as page numbers, are left out.", repeated));
        }

        var layout = new PdfLayout([.. pages.SelectMany(static p => p)]);
        for (var i = 0; i < pages.Count; i++)
        {
            layout.AddPage(pages[i], widths[i]);
        }

        var blocks = layout.Finish();
        AddFormFields(pdf, blocks);
        return blocks;
    }

    private static List<PdfLine> ReadLines(Page page)
    {
        var links = page.GetHyperlinks();
        var words = NearestNeighbourWordExtractor.Instance.GetWords(page.Letters)
            .Where(static w => !string.IsNullOrWhiteSpace(w.Text) && w.TextOrientation is TextOrientation.Horizontal or TextOrientation.Other)
            .SelectMany(w => PdfWord.Create(w, links));
        return PdfLine.Group(words);
    }

    /// <summary>Removes headers, footers, and page numbers: the first or last line when nearly every page repeats it.</summary>
    private static int RemoveRepeatedLines(List<List<PdfLine>> pages)
    {
        var removed = 0;
        if (pages.Count < 2)
        {
            return 0;
        }

        var bodySize = PdfLayout.BodySize([.. pages.SelectMany(static p => p)]);
        foreach (var fromEnd in new[] { false, true })
        {
            for (var round = 0; round < 3; round++)
            {
                var edges = pages.Where(static p => p.Count > 1).Select(p => (Page: p, Line: fromEnd ? p[^1] : p[0])).ToArray();
                var common = edges.GroupBy(static e => DigitsPattern().Replace(e.Line.Text, "#")).MaxBy(static g => g.Count());
                if (common is null || common.Count() < 2 || common.Count() < pages.Count * 0.5 || (pages.Count == 2 && common.First().Line.Size > bodySize * 0.95))
                {
                    break;
                }

                foreach (var (page, line) in common)
                {
                    page.Remove(line);
                    removed++;
                }
            }
        }

        return removed;
    }

    /// <summary>The answers of a form are not part of the text of the page.</summary>
    private static void AddFormFields(PdfDocument pdf, List<BlockNode> blocks)
    {
        if (!pdf.TryGetForm(out var form))
        {
            return;
        }

        foreach (var field in form.GetFields())
        {
            var value = field switch
            {
                AcroTextField text => text.Value,
                AcroCheckboxField { IsChecked: true } => "✓",
                AcroComboBoxField combo => string.Join(", ", combo.SelectedOptions),
                AcroListBoxField list => string.Join(", ", list.SelectedOptions),
                _ => null
            };
            if (!string.IsNullOrWhiteSpace(value))
            {
                var name = field.Information.AlternateName ?? field.Information.PartialName;
                blocks.Add(new ParagraphNode([new TextRunNode(string.IsNullOrWhiteSpace(name) ? value : $"{name}: {value}")]));
            }
        }
    }

    [GeneratedRegex(@"/(?:JavaScript|JS)\b", RegexOptions.CultureInvariant)]
    private static partial Regex JavaScriptPattern();

    [GeneratedRegex(@"\d+", RegexOptions.CultureInvariant)]
    private static partial Regex DigitsPattern();
}