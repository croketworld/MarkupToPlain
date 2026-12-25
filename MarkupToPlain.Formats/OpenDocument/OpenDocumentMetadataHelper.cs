using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Diagnostics;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Formats;
using MarkupToPlain.Formats.Packages;

namespace MarkupToPlain.Formats.OpenDocument;

internal static class OpenDocumentMetadataHelper
{
    public static readonly XNamespace OfficeNs = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";
    public static readonly XNamespace TextNs = "urn:oasis:names:tc:opendocument:xmlns:text:1.0";
    public static readonly XNamespace TableNs = "urn:oasis:names:tc:opendocument:xmlns:table:1.0";
    public static readonly XNamespace DrawNs = "urn:oasis:names:tc:opendocument:xmlns:drawing:1.0";
    public static readonly XNamespace PresentationNs = "urn:oasis:names:tc:opendocument:xmlns:presentation:1.0";
    public static readonly XNamespace SvgNs = "urn:oasis:names:tc:opendocument:xmlns:svg-compatible:1.0";
    public static readonly XNamespace XlinkNs = "http://www.w3.org/1999/xlink";
    public static readonly XNamespace DcNs = "http://purl.org/dc/elements/1.1/";
    public static readonly XNamespace MetaNs = "urn:oasis:names:tc:opendocument:xmlns:meta:1.0";
    public static readonly XNamespace ManifestNs = "urn:oasis:names:tc:opendocument:xmlns:manifest:1.0";

    public static async Task<DocumentMetadata> ReadMetadataAsync(
        SafePackageReader package,
        FormatIdentifier sourceFormat,
        ConversionOptions options,
        List<Diagnostic> diagnostics,
        CancellationToken cancellationToken)
    {
        if (!package.ContainsEntry("meta.xml"))
        {
            return new DocumentMetadata(sourceFormat: sourceFormat);
        }

        var metaDoc = await package.ReadEntryXmlAsync("meta.xml", options, diagnostics, cancellationToken).ConfigureAwait(false);
        var metaRoot = metaDoc?.Root?.Element(OfficeNs + "meta");
        if (metaRoot is null)
        {
            return new DocumentMetadata(sourceFormat: sourceFormat);
        }

        var title = metaRoot.Element(DcNs + "title")?.Value;
        var author = metaRoot.Element(DcNs + "creator")?.Value ?? metaRoot.Element(MetaNs + "initial-creator")?.Value;
        var language = metaRoot.Element(DcNs + "language")?.Value;
        var description = metaRoot.Element(DcNs + "description")?.Value;

        return new DocumentMetadata(title, author, language, description, sourceFormat);
    }

    public static async Task WriteOdfPackageAsync(
        Stream outputStream,
        string mimeType,
        XDocument contentXml,
        DocumentMetadata metadata,
        CancellationToken cancellationToken,
        XDocument? stylesXml = null)
    {
        using var ms = new MemoryStream();
        await WriteOdfArchiveContentsAsync(ms, mimeType, contentXml, stylesXml, metadata, cancellationToken).ConfigureAwait(false);
        var bytes = ms.ToArray();
        await outputStream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
    }

    private static async Task WriteOdfArchiveContentsAsync(
        MemoryStream ms,
        string mimeType,
        XDocument contentXml,
        XDocument? stylesXml,
        DocumentMetadata metadata,
        CancellationToken cancellationToken)
    {
        using var archive = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true);
        await WriteMimeTypeEntryAsync(archive, mimeType, cancellationToken).ConfigureAwait(false);
        await WriteXmlEntryAsync(archive, "META-INF/manifest.xml", BuildManifestXml(mimeType, stylesXml is not null), cancellationToken).ConfigureAwait(false);
        await WriteXmlEntryAsync(archive, "meta.xml", BuildMetaXml(metadata), cancellationToken).ConfigureAwait(false);
        if (stylesXml is not null)
        {
            await WriteXmlEntryAsync(archive, "styles.xml", stylesXml, cancellationToken).ConfigureAwait(false);
        }

        await WriteXmlEntryAsync(archive, "content.xml", contentXml, cancellationToken).ConfigureAwait(false);
    }

    private static async Task WriteMimeTypeEntryAsync(ZipArchive archive, string mimeType, CancellationToken cancellationToken)
    {
        var mimeEntry = archive.CreateEntry("mimetype", CompressionLevel.NoCompression);
        using var mimeStream = await mimeEntry.OpenAsync(cancellationToken).ConfigureAwait(false);
        var mimeBytes = Encoding.ASCII.GetBytes(mimeType);
        await mimeStream.WriteAsync(mimeBytes, cancellationToken).ConfigureAwait(false);
    }

    private static XDocument BuildManifestXml(string mimeType, bool hasStyles) =>
        new(
            new XElement(ManifestNs + "manifest",
                new XAttribute(XNamespace.Xmlns + "manifest", ManifestNs.NamespaceName),
                new XAttribute(ManifestNs + "version", "1.4"),
                new XElement(ManifestNs + "file-entry",
                    new XAttribute(ManifestNs + "full-path", "/"),
                    new XAttribute(ManifestNs + "version", "1.4"),
                    new XAttribute(ManifestNs + "media-type", mimeType)),
                new XElement(ManifestNs + "file-entry",
                    new XAttribute(ManifestNs + "full-path", "content.xml"),
                    new XAttribute(ManifestNs + "media-type", "text/xml")),
                hasStyles
                    ? new XElement(ManifestNs + "file-entry", new XAttribute(ManifestNs + "full-path", "styles.xml"), new XAttribute(ManifestNs + "media-type", "text/xml"))
                    : null,
                new XElement(ManifestNs + "file-entry",
                    new XAttribute(ManifestNs + "full-path", "meta.xml"),
                    new XAttribute(ManifestNs + "media-type", "text/xml"))));

    private static XDocument BuildMetaXml(DocumentMetadata metadata)
    {
        var metaRoot = new XElement(OfficeNs + "meta");
        AddMetaElementIfNotBlank(metaRoot, DcNs + "title", metadata.Title);
        AddMetaElementIfNotBlank(metaRoot, DcNs + "creator", metadata.Author);
        AddMetaElementIfNotBlank(metaRoot, DcNs + "language", metadata.Language);
        AddMetaElementIfNotBlank(metaRoot, DcNs + "description", metadata.Description);

        return new XDocument(
            new XElement(OfficeNs + "document-meta",
                new XAttribute(XNamespace.Xmlns + "office", OfficeNs.NamespaceName),
                new XAttribute(XNamespace.Xmlns + "dc", DcNs.NamespaceName),
                new XAttribute(XNamespace.Xmlns + "meta", MetaNs.NamespaceName),
                new XAttribute(OfficeNs + "version", "1.4"),
                metaRoot));
    }

    private static void AddMetaElementIfNotBlank(XElement metaRoot, XName elementName, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            metaRoot.Add(new XElement(elementName, value));
        }
    }

    private static async Task WriteXmlEntryAsync(
        ZipArchive archive,
        string path,
        XDocument doc,
        CancellationToken cancellationToken)
    {
        var entry = archive.CreateEntry(path, CompressionLevel.Optimal);
        using var entryStream = await entry.OpenAsync(cancellationToken).ConfigureAwait(false);
        var xml = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" + doc.ToString(SaveOptions.DisableFormatting);
        var bytes = new UTF8Encoding(false).GetBytes(xml);
        await entryStream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
    }
}
