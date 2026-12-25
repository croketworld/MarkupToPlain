using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Diagnostics;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Formats;
using CoreDocument = MarkupToPlain.Core.Documents.Document;

namespace MarkupToPlain.Formats.Html;

/// <summary>Reads HTML5 and XHTML documents into the intermediate document model using AngleSharp without script execution.</summary>
public sealed partial class HtmlFormatReader : IFormatReader
{
    private readonly FormatDescriptor _descriptor;

    private readonly HashSet<string> _usedNoteLabels = new(StringComparer.Ordinal);

    /// <summary>Gets the canonical descriptor for HTML5.</summary>
    public static FormatDescriptor HtmlDescriptor { get; } = new(
        new FormatIdentifier("html"),
        "HTML5",
        FormatStatus.Stable,
        FormatCapabilities.Read | FormatCapabilities.Write | FormatCapabilities.Clean,
        [".html", ".htm"],
        ["text/html"],
        "WHATWG HTML",
        "Parsed with AngleSharp with scripting and external resource loading disabled.");

    /// <summary>Gets the canonical descriptor for XHTML.</summary>
    public static FormatDescriptor XhtmlDescriptor { get; } = new(
        new FormatIdentifier("xhtml"),
        "XHTML",
        FormatStatus.Stable,
        FormatCapabilities.Read | FormatCapabilities.Clean,
        [".xhtml", ".xht"],
        ["application/xhtml+xml"],
        "XHTML 1.x / HTML5 XML",
        "Parsed without script execution or external resource loading.");

    /// <summary>Initializes a new <see cref="HtmlFormatReader"/>.</summary>
    public HtmlFormatReader(FormatDescriptor? descriptor = null)
    {
        _descriptor = descriptor ?? HtmlDescriptor;
    }

    /// <inheritdoc />
    public FormatDescriptor Descriptor => _descriptor;

    /// <inheritdoc />
    public async Task<FormatReadResult> ReadAsync(
        FormatInput input,
        ConversionOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();

        var html = await FormatInputTextReader.ReadTextAsync(input, options, cancellationToken).ConfigureAwait(false);
        var parser = new HtmlParser(new HtmlParserOptions
        {
            IsScripting = false,
            IsEmbedded = false
        });

        using var dom = await parser.ParseDocumentAsync(html, cancellationToken).ConfigureAwait(false);
        var diagnostics = new List<Diagnostic>();
        var losses = new List<LossItem>();

        CheckScriptElements(dom, diagnostics, losses);

        var metadata = ExtractMetadata(dom, _descriptor.Id);
        var footnotes = HtmlNotes.Extract(dom, note => ReadNote(note, options), IsPartOfBook ? _usedNoteLabels : []);
        if (IsPartOfBook)
        {
            RemoveInnerLinks(dom);
        }
        var root = (INode?)dom.Body ?? dom.DocumentElement;
        var blocks = new List<BlockNode>();
        if (root is not null)
        {
            ExtractBlocks(root, blocks, options, depth: 0);
        }

        var ir = new CoreDocument(blocks, metadata, footnotes);
        return new FormatReadResult(ir, diagnostics, losses);
    }

    /// <summary>Gets whether the pages read are chapters of one book: notes are numbered together and links between chapters are plain text.</summary>
    internal bool IsPartOfBook { get; init; }

    private static void RemoveInnerLinks(IHtmlDocument dom)
    {
        foreach (var link in dom.QuerySelectorAll("a[href]"))
        {
            var target = link.GetAttribute("href") ?? string.Empty;
            if (!target.Contains("://", StringComparison.Ordinal) && !target.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase))
            {
                link.RemoveAttribute("href");
            }
        }
    }

    /// <summary>Reads a piece of HTML embedded in another format, such as Markdown.</summary>
    internal static List<BlockNode> ReadFragment(string html, ConversionOptions options)
    {
        using var dom = new HtmlParser(new HtmlParserOptions { IsScripting = false }).ParseDocument(html);
        var blocks = new List<BlockNode>();
        if (dom.Body is not null)
        {
            ExtractBlocks(dom.Body, blocks, options, depth: 0);
        }

        return blocks;
    }

    private static List<BlockNode> ReadNote(IElement note, ConversionOptions options)
    {
        var blocks = new List<BlockNode>();
        ExtractBlocks(note, blocks, options, depth: 0);
        return blocks;
    }

    private static void CheckScriptElements(IHtmlDocument dom, List<Diagnostic> diagnostics, List<LossItem> losses)
    {
        var scriptCount = dom.QuerySelectorAll("script").Length;
        if (scriptCount <= 0)
        {
            return;
        }

        diagnostics.Add(new Diagnostic(
            DiagnosticCodes.ActiveContentIgnored,
            DiagnosticSeverity.Info,
            $"Ignored {scriptCount} <script> element(s); scripts are never executed."));
        losses.Add(new LossItem("Scripts", "Active <script> elements are stripped.", scriptCount));
    }

    private static DocumentMetadata ExtractMetadata(IHtmlDocument dom, FormatIdentifier sourceFormat)
    {
        var title = dom.Title;
        string? author = null;
        string? description = null;
        var custom = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var meta in dom.QuerySelectorAll("meta[name][content]"))
        {
            ApplyMetaTag(meta, ref author, ref description, custom);
        }

        var lang = dom.DocumentElement?.GetAttribute("lang");
        var resources = CollectDocumentResources(dom);
        return new DocumentMetadata(title, author, lang, description, sourceFormat, custom, resources);
    }

    private static void ApplyMetaTag(
        IElement meta,
        ref string? author,
        ref string? description,
        Dictionary<string, string> custom)
    {
        var name = meta.GetAttribute("name");
        var content = meta.GetAttribute("content");
        if (string.IsNullOrWhiteSpace(name) || content is null)
        {
            return;
        }

        if (string.Equals(name, "author", StringComparison.OrdinalIgnoreCase))
        {
            author = content;
            return;
        }

        if (string.Equals(name, "description", StringComparison.OrdinalIgnoreCase))
        {
            description = content;
            return;
        }

        custom[name] = content;
    }

    private static List<ResourceReference> CollectDocumentResources(IHtmlDocument dom)
    {
        var resources = new List<ResourceReference>();
        foreach (var anchor in dom.QuerySelectorAll("a[href]"))
        {
            AddResourceIfPresent("link", anchor.GetAttribute("href"), anchor.GetAttribute("title"), resources);
        }

        foreach (var img in dom.QuerySelectorAll("img[src]"))
        {
            AddResourceIfPresent("image", img.GetAttribute("src"), img.GetAttribute("alt"), resources);
        }

        return resources;
    }

    private static void AddResourceIfPresent(
        string kind,
        string? uri,
        string? title,
        List<ResourceReference> resources)
    {
        if (!string.IsNullOrWhiteSpace(uri))
        {
            resources.Add(new ResourceReference(kind, uri, title: title));
        }
    }
}
