using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Diagnostics;
using MarkupToPlain.Core.Resources;

namespace MarkupToPlain.Core.Formats;

/// <summary>Detects input formats deterministically using explicit declaration, signatures, content, media types, and extensions.</summary>
public sealed class FormatDetector : IFormatDetector
{
    private const int HeaderInspectBytes = 8192;
    private const int PdfSignatureLength = 5;
    private const int RtfSignatureLength = 5;
    private const int ZipSignatureLength = 4;
    private const int Utf16BomLength = 2;
    private const byte ZipByte0 = 0x50;
    private const byte ZipByte1 = 0x4B;
    private const byte ZipByte2 = 0x03;
    private const byte ZipByte3 = 0x04;
    private const byte Utf16LeByte0 = 0xFF;
    private const byte Utf16LeByte1 = 0xFE;
    private const char JsonObjectStart = '{';
    private const char JsonArrayStart = '[';
    private const string MimetypeEntryName = "mimetype";
    private const string WordEntryName = "word/document.xml";
    private const string ExcelEntryName = "xl/workbook.xml";
    private const string PowerPointEntryName = "ppt/presentation.xml";
    private const string PdfFormatName = "PDF";
    private const string RtfFormatName = "RTF";
    private const string OdtFormatName = "ODT";
    private const string OdsFormatName = "ODS";
    private const string OdpFormatName = "ODP";
    private const string OdgFormatName = "ODG";
    private const string EpubFormatName = "EPUB";
    private const string DocxFormatName = "DOCX";
    private const string XlsxFormatName = "XLSX";
    private const string PptxFormatName = "PPTX";
    private const string HtmlFormatName = "HTML";
    private const string WebVttFormatName = "WEBVTT";
    private const string SvgFormatName = "SVG";
    private const string MathMlFormatName = "MATHML";
    private const string XhtmlFormatName = "XHTML";
    private const string XmlFormatName = "XML";
    private const string JsonFormatName = "JSON";
    private const string YamlFormatName = "YAML";

    private static readonly HashSet<string> MarkupFormatNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "MARKDOWN", "GFM", "MDX", "ASCIIDOC", "RST", "ORG", "TEXTILE", "MEDIAWIKI", "BBCODE", "LATEX", "TYPST", "CSV", "TSV", "TOML", "SRT", "INI", "PROPERTIES", "JSONL", "JSONC"
    };

    private static readonly HashSet<string> XmlVocabularyNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "DOCBOOK", "JATS", "DITA", "TEI", "OPML", "MATHML", "SVG", "XHTML", "TTML", "RSS", "ATOM"
    };

    private readonly FormatRegistry _registry;

    /// <summary>Initializes a new <see cref="FormatDetector"/>.</summary>
    public FormatDetector(FormatRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        _registry = registry;
    }

    /// <inheritdoc />
    public async Task<FormatDetectionResult> DetectAsync(
        FormatInput input,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        cancellationToken.ThrowIfCancellationRequested();

        var diagnostics = new List<Diagnostic>();

        if (input.DeclaredFormat is FormatIdentifier declared && !declared.IsEmpty)
        {
            return new FormatDetectionResult(declared, FormatDetectionConfidence.Explicit, [declared], diagnostics);
        }

        var header = await ReadHeaderBytesAsync(input.Stream, cancellationToken).ConfigureAwait(false);
        var signatureFormat = DetectBinarySignature(header, input.Stream);
        var contentFormat = signatureFormat is null ? DetectTextContent(header) : null;

        var extensionMatches = _registry.FindByExtension(Path.GetExtension(input.FileName));
        var mediaMatches = _registry.FindByMediaType(input.DeclaredMediaType);

        if (signatureFormat is FormatIdentifier sig)
        {
            CheckConflict(sig, extensionMatches, mediaMatches, diagnostics);
            return new FormatDetectionResult(sig, FormatDetectionConfidence.Signature, [sig], diagnostics);
        }

        if (mediaMatches.Count == 1)
        {
            return BuildMediaMatchResult(mediaMatches[0].Id, contentFormat, input.DeclaredMediaType, diagnostics);
        }

        if (contentFormat is FormatIdentifier generic && extensionMatches.Count == 1 && IsRefinedByExtension(generic, extensionMatches[0].Id))
        {
            return new FormatDetectionResult(extensionMatches[0].Id, FormatDetectionConfidence.Extension, [extensionMatches[0].Id], diagnostics);
        }

        if (contentFormat is FormatIdentifier detectedContent)
        {
            CheckConflict(detectedContent, extensionMatches, mediaMatches, diagnostics);
            return new FormatDetectionResult(detectedContent, FormatDetectionConfidence.Content, [detectedContent], diagnostics);
        }

        if (extensionMatches.Count == 1)
        {
            return new FormatDetectionResult(
                extensionMatches[0].Id,
                FormatDetectionConfidence.Extension,
                [extensionMatches[0].Id],
                diagnostics);
        }

        if (extensionMatches.Count > 1)
        {
            return BuildAmbiguousExtensionResult(extensionMatches, input.FileName, diagnostics);
        }

        diagnostics.Add(new Diagnostic(
            DiagnosticCodes.FormatUnknown,
            DiagnosticSeverity.Error,
            CoreStrings.UnableToDetermineInputFormat));
        return new FormatDetectionResult(null, FormatDetectionConfidence.Unknown, Array.Empty<FormatIdentifier>(), diagnostics);
    }

    /// <summary>
    /// Some first characters are shared: "---" also opens the front matter of Markdown, "[" a link or an attribute line, and "&lt;?xml" every XML vocabulary.
    /// In those cases a known file extension says more than the content.
    /// </summary>
    private static bool IsRefinedByExtension(FormatIdentifier content, FormatIdentifier extension)
    {
        if (content.Value is YamlFormatName or JsonFormatName)
        {
            return MarkupFormatNames.Contains(extension.Value);
        }

        return content.Value is XmlFormatName or SvgFormatName or XhtmlFormatName && XmlVocabularyNames.Contains(extension.Value);
    }

    private static FormatDetectionResult BuildMediaMatchResult(
        FormatIdentifier mediaId,
        FormatIdentifier? contentFormat,
        string? declaredMediaType,
        List<Diagnostic> diagnostics)
    {
        if (contentFormat is FormatIdentifier contentId && !contentId.Equals(mediaId))
        {
            diagnostics.Add(new Diagnostic(
                DiagnosticCodes.FormatAmbiguous,
                DiagnosticSeverity.Warning,
                CoreStrings.Format(CoreStrings.MediaTypeContentConflict, declaredMediaType, mediaId, contentId)));
        }

        return new FormatDetectionResult(mediaId, FormatDetectionConfidence.MediaType, [mediaId], diagnostics);
    }

    private static FormatDetectionResult BuildAmbiguousExtensionResult(
        IReadOnlyList<FormatDescriptor> extensionMatches,
        string? fileName,
        List<Diagnostic> diagnostics)
    {
        var candidates = extensionMatches.Select(static descriptor => descriptor.Id).ToArray();
        diagnostics.Add(new Diagnostic(
            DiagnosticCodes.FormatAmbiguous,
            DiagnosticSeverity.Warning,
            CoreStrings.Format(CoreStrings.AmbiguousExtensionMatch, Path.GetFileName(fileName))));
        return new FormatDetectionResult(candidates[0], FormatDetectionConfidence.Extension, candidates, diagnostics);
    }

    private static void CheckConflict(
        FormatIdentifier detected,
        IReadOnlyList<FormatDescriptor> extensionMatches,
        IReadOnlyList<FormatDescriptor> mediaMatches,
        List<Diagnostic> diagnostics)
    {
        if (extensionMatches.Count > 0 && !ContainsFormat(extensionMatches, detected))
        {
            diagnostics.Add(new Diagnostic(
                DiagnosticCodes.FormatAmbiguous,
                DiagnosticSeverity.Warning,
                CoreStrings.Format(CoreStrings.DetectedFormatDiffersFromExtension, detected)));
        }

        if (mediaMatches.Count > 0 && !ContainsFormat(mediaMatches, detected))
        {
            diagnostics.Add(new Diagnostic(
                DiagnosticCodes.FormatAmbiguous,
                DiagnosticSeverity.Warning,
                CoreStrings.Format(CoreStrings.DetectedFormatDiffersFromMediaType, detected)));
        }
    }

    private static bool ContainsFormat(IReadOnlyList<FormatDescriptor> descriptors, FormatIdentifier id) =>
        descriptors.Any(descriptor => descriptor.Id.Equals(id));

    private static async Task<byte[]> ReadHeaderBytesAsync(Stream stream, CancellationToken cancellationToken)
    {
        if (!stream.CanSeek)
        {
            return Array.Empty<byte>();
        }

        var originalPosition = stream.Position;
        var buffer = new byte[HeaderInspectBytes];
        var read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        stream.Position = originalPosition;
        return read == buffer.Length ? buffer : buffer[..read];
    }

    private static FormatIdentifier? DetectBinarySignature(byte[] header, Stream stream)
    {
        if (IsPdfSignature(header))
        {
            return new FormatIdentifier(PdfFormatName);
        }

        if (IsRtfSignature(header))
        {
            return new FormatIdentifier(RtfFormatName);
        }

        if (IsZipSignature(header))
        {
            return DetectZipPackageFormat(stream);
        }

        return null;
    }

    private static bool IsPdfSignature(byte[] header) =>
        header.Length >= PdfSignatureLength &&
        header[0] == (byte)'%' &&
        header[1] == (byte)'P' &&
        header[2] == (byte)'D' &&
        header[3] == (byte)'F' &&
        header[4] == (byte)'-';

    private static bool IsRtfSignature(byte[] header) =>
        header.Length >= RtfSignatureLength &&
        header[0] == (byte)'{' &&
        header[1] == (byte)'\\' &&
        header[2] == (byte)'r' &&
        header[3] == (byte)'t' &&
        header[4] == (byte)'f';

    private static bool IsZipSignature(byte[] header) =>
        header.Length >= ZipSignatureLength &&
        header[0] == ZipByte0 &&
        header[1] == ZipByte1 &&
        header[2] == ZipByte2 &&
        header[3] == ZipByte3;

    private static FormatIdentifier? DetectZipPackageFormat(Stream stream)
    {
        if (!stream.CanSeek)
        {
            return null;
        }

        var origin = stream.Position;
        try
        {
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
            return InspectZipEntries(archive);
        }
        catch (InvalidDataException)
        {
            return null;
        }
        finally
        {
            stream.Position = origin;
        }
    }

    private static FormatIdentifier? InspectZipEntries(ZipArchive archive)
    {
        var mimetypeEntry = archive.GetEntry(MimetypeEntryName);
        if (mimetypeEntry is not null)
        {
            using var reader = new StreamReader(mimetypeEntry.Open(), Encoding.UTF8);
            var mime = reader.ReadToEnd().Trim().ToUpperInvariant();
            return mime switch
            {
                "APPLICATION/VND.OASIS.OPENDOCUMENT.TEXT" or "APPLICATION/VND.OASIS.OPENDOCUMENT.TEXT-TEMPLATE" => new FormatIdentifier(OdtFormatName),
                "APPLICATION/VND.OASIS.OPENDOCUMENT.SPREADSHEET" or "APPLICATION/VND.OASIS.OPENDOCUMENT.SPREADSHEET-TEMPLATE" => new FormatIdentifier(OdsFormatName),
                "APPLICATION/VND.OASIS.OPENDOCUMENT.PRESENTATION" or "APPLICATION/VND.OASIS.OPENDOCUMENT.PRESENTATION-TEMPLATE" => new FormatIdentifier(OdpFormatName),
                "APPLICATION/VND.OASIS.OPENDOCUMENT.GRAPHICS" or "APPLICATION/VND.OASIS.OPENDOCUMENT.GRAPHICS-TEMPLATE" => new FormatIdentifier(OdgFormatName),
                "APPLICATION/EPUB+ZIP" => new FormatIdentifier(EpubFormatName),
                _ => null
            };
        }

        if (archive.GetEntry(WordEntryName) is not null)
        {
            return new FormatIdentifier(DocxFormatName);
        }

        if (archive.GetEntry(ExcelEntryName) is not null)
        {
            return new FormatIdentifier(XlsxFormatName);
        }

        if (archive.GetEntry(PowerPointEntryName) is not null)
        {
            return new FormatIdentifier(PptxFormatName);
        }

        return null;
    }

    private static FormatIdentifier? DetectTextContent(byte[] header)
    {
        if (header.Length == 0)
        {
            return null;
        }

        var text = DecodeSampleText(header).TrimStart('\uFEFF', ' ', '\t', '\r', '\n');
        if (text.Length == 0)
        {
            return null;
        }

        if (text.StartsWith("<!DOCTYPE html", StringComparison.OrdinalIgnoreCase) ||
            text.StartsWith("<html", StringComparison.OrdinalIgnoreCase))
        {
            return new FormatIdentifier(HtmlFormatName);
        }

        if (text.StartsWith(WebVttFormatName, StringComparison.Ordinal))
        {
            return new FormatIdentifier(WebVttFormatName);
        }

        if (text.StartsWith("<svg", StringComparison.OrdinalIgnoreCase))
        {
            return new FormatIdentifier(SvgFormatName);
        }

        if (text.StartsWith("<math", StringComparison.OrdinalIgnoreCase))
        {
            return new FormatIdentifier(MathMlFormatName);
        }

        if (text.StartsWith("<?xml", StringComparison.OrdinalIgnoreCase))
        {
            return ClassifyXmlHeaderText(text);
        }

        if (text.StartsWith(JsonObjectStart, StringComparison.Ordinal) ||
            text.StartsWith(JsonArrayStart, StringComparison.Ordinal))
        {
            return new FormatIdentifier(JsonFormatName);
        }

        if (text.StartsWith("---", StringComparison.Ordinal))
        {
            return new FormatIdentifier(YamlFormatName);
        }

        return null;
    }

    private static FormatIdentifier ClassifyXmlHeaderText(string text)
    {
        if (text.Contains("<svg", StringComparison.OrdinalIgnoreCase))
        {
            return new FormatIdentifier(SvgFormatName);
        }

        if (text.Contains("xhtml", StringComparison.OrdinalIgnoreCase))
        {
            return new FormatIdentifier(XhtmlFormatName);
        }

        return new FormatIdentifier(XmlFormatName);
    }

    private static string DecodeSampleText(byte[] header)
    {
        if (header.Length >= Utf16BomLength && header[0] == Utf16LeByte0 && header[1] == Utf16LeByte1)
        {
            return Encoding.Unicode.GetString(header);
        }

        if (header.Length >= Utf16BomLength && header[0] == Utf16LeByte1 && header[1] == Utf16LeByte0)
        {
            return Encoding.BigEndianUnicode.GetString(header);
        }

        return Encoding.UTF8.GetString(header);
    }
}
