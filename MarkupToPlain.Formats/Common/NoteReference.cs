using MarkupToPlain.Core.Documents.Inline;

namespace MarkupToPlain.Formats.Common;

/// <summary>Creates the "[^label]" run that every reader uses to point to a note.</summary>
internal static class NoteReference
{
    public static TextRunNode Create(string label) => new(string.Concat("[^", label, "]"));
}