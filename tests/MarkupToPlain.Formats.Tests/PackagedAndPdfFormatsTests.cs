using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Diagnostics;
using MarkupToPlain.Core.Formats;
using MarkupToPlain.Formats;
using MarkupToPlain.Formats.Packages;
using Xunit;

namespace MarkupToPlain.Formats.Tests;

/// <summary>Integration tests for ZIP-packaged document formats (ODT, ODS, ODP, EPUB, DOCX) and PDF.</summary>
public sealed class PackagedAndPdfFormatsTests
{
    private readonly DocumentConversionEngine _engine = FormatCatalog.CreateDefaultEngine();

    /// <summary>Verifies SafePackageReader rejects archive entries with directory traversal paths.</summary>
    [Fact]
    public static async Task SafePackageReaderRejectsZipSlipTraversalPaths()
    {
        var zipBytes = BuildMaliciousZipBytes();
        using var ms = new MemoryStream(zipBytes, writable: false);
        var (package, diagnostics) = await SafePackageReader.OpenAsync(ms, 1024 * 1024).ConfigureAwait(true);
        using (package)
        {
            Assert.Null(package);
            Assert.Contains(diagnostics, static d => d.Code == DiagnosticCodes.UnsafeArchiveEntry);
        }
    }

    /// <summary>Verifies ODT writer and reader round-trip headings, paragraphs, and list items.</summary>
    [Fact]
    public async Task OdtWriterAndReaderRoundTripContent()
    {
        const string md = "# Quarterly Report\n\nSummary paragraph.\n\n- Alpha\n- Beta";
        using var mdInput = FormatInput.FromText(md, new FormatIdentifier("markdown"), "report.md");

        var toOdt = await _engine.ConvertAsync(mdInput, new FormatIdentifier("odt")).ConfigureAwait(true);
        Assert.True(toOdt.Succeeded);
        Assert.True(toOdt.BinaryContent.Length > 0);

        using var odtStream = new MemoryStream(toOdt.BinaryContent.ToArray(), writable: false);
        using var odtInput = new FormatInput(odtStream, "report.odt");
        var backToTxt = await _engine.ConvertAsync(odtInput, new FormatIdentifier("txt")).ConfigureAwait(true);

        Assert.True(backToTxt.Succeeded);
        Assert.Contains("Quarterly Report", backToTxt.Content, System.StringComparison.Ordinal);
        Assert.Contains("Alpha", backToTxt.Content, System.StringComparison.Ordinal);
    }

    /// <summary>Verifies ODS spreadsheets extract cached cell values without evaluating formulas.</summary>
    [Fact]
    public async Task OdsPreservesValuesWithoutExecutingFormulas()
    {
        var zipBytes = BuildZipBytes(
            ("mimetype", "application/vnd.oasis.opendocument.spreadsheet"),
            ("content.xml",
                "<office:document-content xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" xmlns:table=\"urn:oasis:names:tc:opendocument:xmlns:table:1.0\" xmlns:text=\"urn:oasis:names:tc:opendocument:xmlns:text:1.0\">" +
                "<office:body><office:spreadsheet><table:table table:name=\"Budget\">" +
                "<table:table-row><table:table-cell table:formula=\"of:=SUM([.A1:.A2])\" office:value-type=\"float\" office:value=\"30\"><text:p>30</text:p></table:table-cell></table:table-row>" +
                "</table:table></office:spreadsheet></office:body></office:document-content>"));

        using var ms = new MemoryStream(zipBytes, writable: false);
        using var input = new FormatInput(ms, "budget.ods");
        var result = await _engine.ConvertAsync(input, new FormatIdentifier("txt")).ConfigureAwait(true);

        Assert.True(result.Succeeded);
        Assert.Contains("Budget", result.Content, System.StringComparison.Ordinal);
        Assert.Contains("30", result.Content, System.StringComparison.Ordinal);
        Assert.True(result.LossReport.HasLoss);
    }

    /// <summary>Verifies the sheet of a workbook becomes the rows of a CSV, and that the sheets left out are reported.</summary>
    [Theory]
    [InlineData("xlsx", "Totals", "Total,2", false)]
    [InlineData("xlsx", null, "Item,1", true)]
    [InlineData("ods", "Totals", "Total,2", false)]
    [InlineData("ods", null, "Item,1", true)]
    public async Task WorkbookSheetBecomesCsvRows(string format, string? sheet, string expected, bool losesSheets)
    {
        using var ms = new MemoryStream(format == "ods" ? BuildOds() : BuildXlsx(), writable: false);
        using var input = new FormatInput(ms, "book." + format);
        var options = new ConversionOptions();
        if (sheet is not null)
        {
            options = new ConversionOptions { FormatOptions = new System.Collections.Generic.Dictionary<string, string> { ["sheet"] = sheet } };
        }

        var result = await _engine.ConvertAsync(input, new FormatIdentifier("csv"), options).ConfigureAwait(true);

        Assert.True(result.Succeeded);
        Assert.Equal(expected, result.Content);
        Assert.Equal(losesSheets, result.LossReport.HasLoss);
    }

    private static byte[] BuildXlsx()
    {
        const string main = "xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"";
        const string office = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        const string relationships = "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">";
        return BuildZipBytes(
            ("[Content_Types].xml", "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"xml\" ContentType=\"application/xml\"/></Types>"),
            ("_rels/.rels", relationships + "<Relationship Id=\"a\" Type=\"" + office + "/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>"),
            ("xl/workbook.xml", "<workbook " + main + " xmlns:r=\"" + office + "\"><sheets><sheet name=\"Data\" sheetId=\"1\" r:id=\"a\"/><sheet name=\"Totals\" sheetId=\"2\" r:id=\"b\"/></sheets></workbook>"),
            ("xl/_rels/workbook.xml.rels", relationships + "<Relationship Id=\"a\" Type=\"" + office + "/worksheet\" Target=\"worksheets/s1.xml\"/><Relationship Id=\"b\" Type=\"" + office + "/worksheet\" Target=\"worksheets/s2.xml\"/></Relationships>"),
            ("xl/worksheets/s1.xml", BuildXlsxSheet(main, "Item", "1")),
            ("xl/worksheets/s2.xml", BuildXlsxSheet(main, "Total", "2")));
    }

    private static string BuildXlsxSheet(string main, string text, string number) =>
        "<worksheet " + main + "><sheetData><row r=\"1\"><c r=\"A1\" t=\"inlineStr\"><is><t>" + text + "</t></is></c><c r=\"B1\"><v>" + number + "</v></c></row></sheetData></worksheet>";

    private static byte[] BuildOds() => BuildZipBytes(
        ("mimetype", "application/vnd.oasis.opendocument.spreadsheet"),
        ("content.xml",
            "<office:document-content xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" xmlns:table=\"urn:oasis:names:tc:opendocument:xmlns:table:1.0\" xmlns:text=\"urn:oasis:names:tc:opendocument:xmlns:text:1.0\">" +
            "<office:body><office:spreadsheet>" + BuildOdsSheet("Data", "Item", "1") + BuildOdsSheet("Totals", "Total", "2") + "</office:spreadsheet></office:body></office:document-content>"));

    private static string BuildOdsSheet(string name, string text, string number) =>
        "<table:table table:name=\"" + name + "\"><table:table-row><table:table-cell><text:p>" + text + "</text:p></table:table-cell>" +
        "<table:table-cell office:value-type=\"float\" office:value=\"" + number + "\"><text:p>" + number + "</text:p></table:table-cell></table:table-row></table:table>";

    /// <summary>Verifies ODP presentation extraction respects IncludeHiddenContent for speaker notes.</summary>
    [Fact]
    public async Task OdpRespectsIncludeHiddenContentForSpeakerNotes()
    {
        var zipBytes = BuildZipBytes(
            ("mimetype", "application/vnd.oasis.opendocument.presentation"),
            ("content.xml",
                "<office:document-content xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" xmlns:draw=\"urn:oasis:names:tc:opendocument:xmlns:drawing:1.0\" xmlns:presentation=\"urn:oasis:names:tc:opendocument:xmlns:presentation:1.0\" xmlns:text=\"urn:oasis:names:tc:opendocument:xmlns:text:1.0\">" +
                "<office:body><office:presentation><draw:page draw:name=\"Intro\">" +
                "<draw:frame><draw:text-box><text:p>Visible Slide</text:p></draw:text-box></draw:frame>" +
                "<presentation:notes><draw:frame><draw:text-box><text:p>Hidden Note</text:p></draw:text-box></draw:frame></presentation:notes>" +
                "</draw:page></office:presentation></office:body></office:document-content>"));

        using var msWithout = new MemoryStream(zipBytes, writable: false);
        using var hiddenOff = new FormatInput(msWithout, "deck.odp");
        var withoutNotes = await _engine.ConvertAsync(hiddenOff, new FormatIdentifier("txt")).ConfigureAwait(true);
        Assert.DoesNotContain("Hidden Note", withoutNotes.Content, System.StringComparison.Ordinal);

        using var msWith = new MemoryStream(zipBytes, writable: false);
        using var hiddenOn = new FormatInput(msWith, "deck.odp");
        var withNotes = await _engine.ConvertAsync(hiddenOn, new FormatIdentifier("txt"), new ConversionOptions { IncludeHiddenContent = true }).ConfigureAwait(true);
        Assert.Contains("Hidden Note", withNotes.Content, System.StringComparison.Ordinal);
    }

    /// <summary>Verifies EPUB reader follows OPF spine order and omits active script blocks.</summary>
    [Fact]
    public async Task EpubReadsSpineChaptersInOrderWithoutScripts()
    {
        var zipBytes = BuildZipBytes(
            ("mimetype", "application/epub+zip"),
            ("META-INF/container.xml", "<container xmlns=\"urn:oasis:names:tc:opendocument:xmlns:container\" version=\"1.0\"><rootfiles><rootfile full-path=\"OEBPS/content.opf\"/></rootfiles></container>"),
            ("OEBPS/content.opf", "<package xmlns=\"http://www.idpf.org/2007/opf\"><metadata xmlns:dc=\"http://purl.org/dc/elements/1.1/\"><dc:title>Book</dc:title></metadata><manifest><item id=\"c1\" href=\"ch1.xhtml\"/></manifest><spine><itemref idref=\"c1\"/></spine></package>"),
            ("OEBPS/ch1.xhtml", "<html xmlns=\"http://www.w3.org/1999/xhtml\"><body><h1>Chapter One</h1><script>evil()</script><p>Story text.</p></body></html>"));

        using var ms = new MemoryStream(zipBytes, writable: false);
        using var input = new FormatInput(ms, "book.epub");
        var result = await _engine.ConvertAsync(input, new FormatIdentifier("txt")).ConfigureAwait(true);

        Assert.True(result.Succeeded);
        Assert.Contains("Chapter One", result.Content, System.StringComparison.Ordinal);
        Assert.Contains("Story text.", result.Content, System.StringComparison.Ordinal);
        Assert.DoesNotContain("evil", result.Content, System.StringComparison.Ordinal);
    }

    /// <summary>Verifies DOCX reader ignores embedded VBA macro projects and extracts body paragraphs.</summary>
    [Fact]
    public async Task DocxIgnoresVbaMacrosAndExtractsBodyText()
    {
        var zipBytes = BuildZipBytes(
            ("word/document.xml", "<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body><w:p><w:pPr><w:pStyle w:val=\"Heading1\"/></w:pPr><w:r><w:t>Spec</w:t></w:r></w:p><w:p><w:r><w:t>Body line.</w:t></w:r></w:p></w:body></w:document>"),
            ("word/vbaProject.bin", "binary-macro-payload"));

        using var ms = new MemoryStream(zipBytes, writable: false);
        using var input = new FormatInput(ms, "spec.docx");
        var result = await _engine.ConvertAsync(input, new FormatIdentifier("txt")).ConfigureAwait(true);

        Assert.True(result.Succeeded);
        Assert.Contains("Spec", result.Content, System.StringComparison.Ordinal);
        Assert.Contains("Body line.", result.Content, System.StringComparison.Ordinal);
        Assert.Contains(result.Diagnostics, static d => d.Code == DiagnosticCodes.ActiveContentIgnored);
    }

    /// <summary>Verifies PDF reader extracts text operators and reports scanned documents without text.</summary>
    [Fact]
    public async Task PdfExtractsTextOperatorsAndFlagsScannedDocuments()
    {
        const string textualPdf = "%PDF-1.4\n1 0 obj << /Type /Page >> endobj\n2 0 obj << /Length 36 >>\nstream\nBT\n(Hello PDF World) Tj\nET\nendstream\nendobj\n";
        using var textInput = FormatInput.FromText(textualPdf, new FormatIdentifier("pdf"), "text.pdf");
        var textResult = await _engine.ConvertAsync(textInput, new FormatIdentifier("txt")).ConfigureAwait(true);
        Assert.True(textResult.Succeeded);
        Assert.Contains("Hello PDF World", textResult.Content, System.StringComparison.Ordinal);

        const string scannedPdf = "%PDF-1.4\n1 0 obj << /Type /Page >> endobj\n";
        using var scannedInput = FormatInput.FromText(scannedPdf, new FormatIdentifier("pdf"), "scan.pdf");
        var scannedResult = await _engine.ConvertAsync(scannedInput, new FormatIdentifier("txt")).ConfigureAwait(true);
        Assert.True(scannedResult.LossReport.HasLoss);
        Assert.Contains(scannedResult.LossReport.Items, static i => i.Feature == "ScannedOrNonSelectablePdf");
    }

    private static byte[] BuildMaliciousZipBytes()
    {
        using var ms = new MemoryStream();
        WriteMaliciousEntry(ms);
        return ms.ToArray();
    }

    private static void WriteMaliciousEntry(MemoryStream ms)
    {
        using var archive = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true);
        var entry = archive.CreateEntry("../../etc/passwd");
        using var entryStream = entry.Open();
        using var writer = new StreamWriter(entryStream, Encoding.UTF8);
        writer.Write("malicious");
    }

    private static byte[] BuildZipBytes(params (string Path, string Content)[] entries)
    {
        using var ms = new MemoryStream();
        WriteZipEntries(ms, entries);
        return ms.ToArray();
    }

    private static void WriteZipEntries(MemoryStream ms, (string Path, string Content)[] entries)
    {
        using var archive = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true);
        foreach (var (path, content) in entries)
        {
            var entry = archive.CreateEntry(path, CompressionLevel.NoCompression);
            using var entryStream = entry.Open();
            using var writer = new StreamWriter(entryStream, new UTF8Encoding(false));
            writer.Write(content);
        }
    }
}
