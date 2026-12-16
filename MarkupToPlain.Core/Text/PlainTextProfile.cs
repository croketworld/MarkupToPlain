namespace MarkupToPlain.Core.Text;

/// <summary>Defines rendering profiles for plain-text output.</summary>
public enum PlainTextProfile
{
    /// <summary>Human-readable text with balanced paragraph and block spacing.</summary>
    Readable = 0,

    /// <summary>Structured plain text preserving headings, lists, tables, and link/image cues.</summary>
    Accessible = 1,

    /// <summary>Reduced whitespace and compact line breaks.</summary>
    Compact = 2,

    /// <summary>Maximum preservation of source text and original line breaks.</summary>
    Verbatim = 3
}
