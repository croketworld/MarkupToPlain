using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;

namespace MarkupToPlain.Formats.Common;

/// <summary>The notes of a document and the places in the text that point to them.</summary>
internal sealed partial class DocumentNotes
{
    private readonly Dictionary<string, Note> _byLabel = new(StringComparer.Ordinal);

    public DocumentNotes(Document document, ConversionOptions options)
    {
        if (!options.IncludeFootnotes)
        {
            return;
        }

        foreach (var note in document.Footnotes.Select(static n => (n.Label, n.Blocks, IsEndnote: false))
            .Concat(document.Endnotes.Select(static n => (n.Label, n.Blocks, IsEndnote: true))))
        {
            _byLabel.TryAdd(note.Label, new Note(note.Label, _byLabel.Count + 1, note.Blocks, note.IsEndnote));
        }
    }

    public IEnumerable<Note> All => _byLabel.Values.OrderBy(static n => n.Number);

    /// <summary>Divides a text into plain pieces and references to notes that exist.</summary>
    public IEnumerable<(string Text, Note? Note)> Split(string text)
    {
        var start = 0;
        foreach (Match match in ReferencePattern().Matches(text))
        {
            if (!_byLabel.TryGetValue(match.Groups["label"].Value, out var note))
            {
                continue;
            }

            if (match.Index > start)
            {
                yield return (text[start..match.Index], null);
            }

            yield return (string.Empty, note);
            start = match.Index + match.Length;
        }

        if (start < text.Length)
        {
            yield return (text[start..], null);
        }
    }

    [GeneratedRegex(@"\[\^(?<label>[^\]\s]+)\]", RegexOptions.CultureInvariant)]
    private static partial Regex ReferencePattern();

    internal sealed record Note(string Label, int Number, IReadOnlyList<BlockNode> Blocks, bool IsEndnote);
}