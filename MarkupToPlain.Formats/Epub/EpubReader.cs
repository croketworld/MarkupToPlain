using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Diagnostics;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Formats;
using MarkupToPlain.Formats.Html;
using MarkupToPlain.Formats.Packages;

namespace MarkupToPlain.Formats.Epub;

/// <summary>Reads EPUB 2 and EPUB 3 archives safely by following OPF spine order without executing scripts or fetching remote resources.</summary>
public sealed class EpubReader : IFormatReader
{
    private static readonly XNamespace ContainerNs = "urn:oasis:names:tc:opendocument:xmlns:container";

    /// <summary>Gets the canonical descriptor for EPUB 2/3.</summary>
    public static FormatDescriptor EpubDescriptor { get; } = new(
        new FormatIdentifier("epub"),
        "EPUB (2 / 3)",
        FormatStatus.Partial,
        FormatCapabilities.Read | FormatCapabilities.Clean,
        [".epub"],
        ["application/epub+zip"],
        "EPUB 2.0 / 3.x",
        "Reads container.xml, OPF metadata/manifest/spine, and XHTML chapters in reading order without executing scripts.");

    /// <inheritdoc />
    public FormatDescriptor Descriptor => EpubDescriptor;

    /// <inheritdoc />
    public async Task<FormatReadResult> ReadAsync(
        FormatInput input,
        ConversionOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();

        var (package, diagnostics) = await SafePackageReader
            .OpenAsync(input.Stream, options.MaxInputBytes, cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        var diagList = new List<Diagnostic>(diagnostics);

        if (package is null)
        {
            return new FormatReadResult(null, diagList);
        }

        using var ownedPackage = package;
        var containerDoc = await ownedPackage
            .ReadEntryXmlAsync("META-INF/container.xml", options, diagList, cancellationToken)
            .ConfigureAwait(false);

        var opfPath = containerDoc?.Root?
            .Element(ContainerNs + "rootfiles")?
            .Element(ContainerNs + "rootfile")?
            .Attribute("full-path")?.Value;

        if (string.IsNullOrWhiteSpace(opfPath))
        {
            EnsureMissingOpfDiagnostic(diagList);
            return new FormatReadResult(null, diagList);
        }

        var opfDoc = await ownedPackage
            .ReadEntryXmlAsync(opfPath, options, diagList, cancellationToken)
            .ConfigureAwait(false);
        if (opfDoc?.Root is null)
        {
            return new FormatReadResult(null, diagList);
        }

        var opfDir = GetParentDirectory(opfPath);
        var metadata = ExtractOpfMetadata(opfDoc.Root);
        var manifest = BuildManifestMap(opfDoc.Root, opfDir);
        var spineIds = ExtractSpineIds(opfDoc.Root);

        var blocks = new List<BlockNode>();
        var losses = new List<LossItem>();
        var footnotes = new List<FootnoteNode>();
        var htmlReader = new HtmlFormatReader(HtmlFormatReader.XhtmlDescriptor) { IsPartOfBook = true };

        foreach (var idRef in spineIds)
        {
            await ReadSpineChapterAsync(ownedPackage, idRef, manifest, htmlReader, options, diagList, losses, blocks, footnotes, cancellationToken).ConfigureAwait(false);
        }

        return new FormatReadResult(new Document(blocks, metadata, footnotes), diagList, losses);
    }

    private static void EnsureMissingOpfDiagnostic(List<Diagnostic> diagnostics)
    {
        if (!diagnostics.Any(static d => d.Severity == DiagnosticSeverity.Error))
        {
            diagnostics.Add(new Diagnostic(
                DiagnosticCodes.InvalidSyntax,
                DiagnosticSeverity.Error,
                "EPUB archive is missing valid OPF rootfile path in META-INF/container.xml."));
        }
    }

    private static async Task ReadSpineChapterAsync(
        SafePackageReader package,
        string idRef,
        Dictionary<string, string> manifest,
        HtmlFormatReader htmlReader,
        ConversionOptions options,
        List<Diagnostic> diagList,
        List<LossItem> losses,
        List<BlockNode> blocks,
        List<FootnoteNode> footnotes,
        CancellationToken cancellationToken)
    {
        if (!manifest.TryGetValue(idRef, out var chapterPath))
        {
            return;
        }

        var chapterBytes = await package.ReadEntryBytesAsync(chapterPath, cancellationToken).ConfigureAwait(false);
        if (chapterBytes is null)
        {
            return;
        }

        using var ms = new System.IO.MemoryStream(chapterBytes, writable: false);
        using var chapterInput = new FormatInput(ms, chapterPath, "application/xhtml+xml", HtmlFormatReader.XhtmlDescriptor.Id, options.DefaultEncoding);
        var chapterResult = await htmlReader.ReadAsync(chapterInput, options, cancellationToken).ConfigureAwait(false);

        diagList.AddRange(chapterResult.Diagnostics);
        losses.AddRange(chapterResult.LossItems);

        if (chapterResult.Document is not null && chapterResult.Document.Blocks.Count > 0)
        {
            blocks.Add(new SectionNode(chapterResult.Document.Blocks));
            footnotes.AddRange(chapterResult.Document.Footnotes);
        }
    }

    private static DocumentMetadata ExtractOpfMetadata(XElement opfRoot)
    {
        var metadataEl = opfRoot.Elements().FirstOrDefault(static e => e.Name.LocalName == "metadata");
        if (metadataEl is null)
        {
            return new DocumentMetadata(sourceFormat: EpubDescriptor.Id);
        }

        var title = metadataEl.Descendants().FirstOrDefault(static e => e.Name.LocalName == "title")?.Value;
        var authors = metadataEl.Descendants().Where(static e => e.Name.LocalName == "creator").Select(static e => e.Value.Trim()).ToArray();
        var author = authors.Length == 0 ? null : string.Join(", ", authors);
        var lang = metadataEl.Descendants().FirstOrDefault(static e => e.Name.LocalName == "language")?.Value;
        var desc = metadataEl.Descendants().FirstOrDefault(static e => e.Name.LocalName == "description")?.Value;

        return new DocumentMetadata(title, author, lang, desc, EpubDescriptor.Id);
    }

    private static Dictionary<string, string> BuildManifestMap(XElement opfRoot, string opfDir)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        var manifest = opfRoot.Elements().FirstOrDefault(static e => e.Name.LocalName == "manifest");
        if (manifest is null)
        {
            return map;
        }

        foreach (var item in manifest.Elements().Where(static e => e.Name.LocalName == "item"))
        {
            TryAddManifestItem(item, opfDir, map);
        }

        return map;
    }

    private static void TryAddManifestItem(XElement item, string opfDir, Dictionary<string, string> map)
    {
        var id = item.Attribute("id")?.Value;
        var href = item.Attribute("href")?.Value;
        var isIndex = item.Attribute("properties")?.Value.Split(' ').Contains("nav") == true;
        if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(href) || isIndex)
        {
            return;
        }

        var combined = string.IsNullOrEmpty(opfDir) ? Uri.UnescapeDataString(href) : string.Concat(opfDir, "/", Uri.UnescapeDataString(href));
        if (SafePackageReader.TryNormalizeSafePath(combined, out var normalized))
        {
            map[id] = normalized;
        }
    }

    private static List<string> ExtractSpineIds(XElement opfRoot)
    {
        var spine = opfRoot.Elements().FirstOrDefault(static e => e.Name.LocalName == "spine");
        if (spine is null)
        {
            return [];
        }

        return spine.Elements()
            .Where(static e => e.Name.LocalName == "itemref")
            .Select(static itemref => itemref.Attribute("idref")?.Value)
            .Where(static idref => !string.IsNullOrWhiteSpace(idref))
            .Select(static idref => idref!)
            .ToList();
    }

    private static string GetParentDirectory(string path)
    {
        var idx = path.LastIndexOf('/', StringComparison.Ordinal);
        return idx > 0 ? path[..idx] : string.Empty;
    }
}
