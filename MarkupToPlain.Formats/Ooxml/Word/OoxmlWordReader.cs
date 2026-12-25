using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Formats;

namespace MarkupToPlain.Formats.Ooxml.Word;

/// <summary>Reads OOXML WordprocessingML (.docx) packages safely without executing macros or active content.</summary>
public sealed class OoxmlWordReader : IFormatReader
{
    /// <summary>Gets the canonical descriptor for OOXML WordprocessingML (.docx).</summary>
    public static FormatDescriptor DocxDescriptor { get; } = new(
        new FormatIdentifier("docx"),
        "Office Open XML Word (DOCX)",
        FormatStatus.Partial,
        FormatCapabilities.Read | FormatCapabilities.Clean,
        [".docx"],
        ["application/vnd.openxmlformats-officedocument.wordprocessingml.document"],
        "ECMA-376 / ISO/IEC 29500 subset",
        "Extracts headings, paragraphs, formatting runs, hyperlinks, lists, tables, footnotes, endnotes, and core metadata without executing macros.");

    /// <inheritdoc />
    public FormatDescriptor Descriptor => DocxDescriptor;

    /// <inheritdoc />
    public async Task<FormatReadResult> ReadAsync(
        FormatInput input,
        ConversionOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();

        var (opened, diagnostics) = await OoxmlPackage.OpenAsync(input, options, cancellationToken).ConfigureAwait(false);
        if (opened is null)
        {
            return new FormatReadResult(null, diagnostics);
        }

        using var package = opened;
        var (root, path) = await package.ReadMainAsync("word/document.xml", "DOCX").ConfigureAwait(false);
        if (root is null)
        {
            return new FormatReadResult(null, diagnostics, package.Losses);
        }

        var relationships = await package.ReadRelationshipsAsync(path).ConfigureAwait(false);
        var styles = new WordStyles(
            await package.ReadAsync(FindPart(relationships, "/styles")).ConfigureAwait(false),
            await package.ReadAsync(FindPart(relationships, "/numbering")).ConfigureAwait(false));
        var metadata = await package.ReadMetadataAsync(DocxDescriptor.Id).ConfigureAwait(false);

        var footnotes = new List<string>();
        var endnotes = new List<string>();
        var parser = new WordParser(options, styles, relationships, (isEndnote, id) => LabelOf(isEndnote ? endnotes : footnotes, id, isEndnote));
        var body = WordStyles.Child(root, "body");
        var blocks = body is null ? [] : parser.ReadBlocks(body);

        var footnoteBlocks = await ReadNotesAsync(package, FindPart(relationships, "/footnotes"), options, styles).ConfigureAwait(false);
        var endnoteBlocks = await ReadNotesAsync(package, FindPart(relationships, "/endnotes"), options, styles).ConfigureAwait(false);
        AddLosses(parser, package.Losses);
        var document = new Document(
            blocks,
            metadata,
            footnotes.Where(footnoteBlocks.ContainsKey).Select(id => new FootnoteNode(LabelOf(footnotes, id, isEndnote: false), footnoteBlocks[id])).ToArray(),
            endnotes.Where(endnoteBlocks.ContainsKey).Select(id => new EndnoteNode(LabelOf(endnotes, id, isEndnote: true), endnoteBlocks[id])).ToArray());
        return new FormatReadResult(document, diagnostics, package.Losses);
    }

    /// <summary>Notes are numbered in reading order. Endnotes get an "e" so that they are not taken for footnotes.</summary>
    private static string LabelOf(List<string> notes, string id, bool isEndnote)
    {
        var index = notes.IndexOf(id);
        if (index < 0)
        {
            notes.Add(id);
            index = notes.Count - 1;
        }

        var number = (index + 1).ToString(CultureInfo.InvariantCulture);
        return isEndnote ? "e" + number : number;
    }

    private static string? FindPart(Dictionary<string, OoxmlRelationship> relationships, string type) =>
        relationships.Values.FirstOrDefault(r => r.Type.EndsWith(type, StringComparison.Ordinal))?.Target;

    private static async Task<Dictionary<string, List<BlockNode>>> ReadNotesAsync(OoxmlPackage package, string? path, ConversionOptions options, WordStyles styles)
    {
        var notes = new Dictionary<string, List<BlockNode>>(StringComparer.Ordinal);
        var root = await package.ReadAsync(path).ConfigureAwait(false);
        if (root is null)
        {
            return notes;
        }

        var parser = new WordParser(options, styles, await package.ReadRelationshipsAsync(path!).ConfigureAwait(false));
        foreach (var note in root.Elements().Where(static n => WordStyles.Value(n, "type") is null or "normal"))
        {
            notes[WordStyles.Value(note, "id") ?? string.Empty] = parser.ReadBlocks(note);
        }

        return notes;
    }

    private static void AddLosses(WordParser parser, List<LossItem> losses)
    {
        if (parser.HiddenRuns > 0)
        {
            losses.Add(new LossItem("HiddenText", "Hidden text omitted because IncludeHiddenContent is false.", parser.HiddenRuns));
        }

        if (parser.DeletedRuns > 0)
        {
            losses.Add(new LossItem("TrackedDeletions", "Text deleted with change tracking is left out; inserted text is kept.", parser.DeletedRuns));
        }
    }
}
