using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Diagnostics;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;
namespace MarkupToPlain.Formats.Common;

/// <summary>State shared by a line-based parser and the parsers it creates for nested content.</summary>
internal sealed class LineMarkupContext(ConversionOptions options)
{
    private readonly Dictionary<string, List<BlockNode>> _notes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _namedNotes = new(StringComparer.Ordinal);
    private readonly List<string> _noteOrder = [];

    public ConversionOptions Options { get; } = options;

    public string? Title { get; set; }

    public string? Author { get; set; }

    public string? Language { get; set; }

    public Dictionary<string, string> Properties { get; } = new(StringComparer.OrdinalIgnoreCase);

    public int IgnoredExternalContent { get; set; }

    public int UnknownCommands { get; set; }

    public int Depth { get; set; }

    public bool CanNest => Depth < Options.MaxDepth;

    /// <summary>Returns the text that marks a footnote in a paragraph.</summary>
    public TextRunNode ReferenceNote(string label)
    {
        RegisterLabel(label);
        return NoteReference.Create(label);
    }

    public void DefineNote(string label, List<BlockNode> blocks)
    {
        RegisterLabel(label);
        _notes[label] = blocks;
    }

    /// <summary>Adds a note written inside a paragraph and returns its mark.</summary>
    public TextRunNode AddInlineNote(List<BlockNode> blocks, string name = "")
    {
        var number = _noteOrder.Count + 1;
        var label = number.ToString(CultureInfo.InvariantCulture);
        while (_noteOrder.Contains(label))
        {
            number++;
            label = number.ToString(CultureInfo.InvariantCulture);
        }

        DefineNote(label, blocks);
        if (name.Length > 0)
        {
            _namedNotes[name] = label;
        }

        return NoteReference.Create(label);
    }

    /// <summary>Returns the mark of a note that was given a name when it was written, or null.</summary>
    public TextRunNode? FindNamedNote(string name) => _namedNotes.TryGetValue(name, out var label) ? NoteReference.Create(label) : null;

    public List<FootnoteNode> BuildFootnotes() =>
        _noteOrder.Where(_notes.ContainsKey).Select(label => new FootnoteNode(label, _notes[label])).ToList();

    private void RegisterLabel(string label)
    {
        if (!_noteOrder.Contains(label))
        {
            _noteOrder.Add(label);
        }
    }
}