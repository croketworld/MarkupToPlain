using System;

namespace MarkupToPlain.Formats.Common;

/// <summary>Reads text character by character for languages whose commands can span lines.</summary>
internal sealed class TextScanner(string text)
{
    public string Text { get; } = text;

    public int Position { get; set; }

    public bool AtEnd => Position >= Text.Length;

    public char Current => Position < Text.Length ? Text[Position] : '\0';

    public char Peek(int offset = 1) => Position + offset < Text.Length ? Text[Position + offset] : '\0';

    public bool StartsWith(string value) => string.CompareOrdinal(Text, Position, value, 0, value.Length) == 0;

    public void SkipSpaces()
    {
        while (Current is ' ' or '\t')
        {
            Position++;
        }
    }

    public void SkipWhiteSpace()
    {
        while (!AtEnd && char.IsWhiteSpace(Current))
        {
            Position++;
        }
    }

    public string ReadLine()
    {
        var end = Text.IndexOf('\n', Position, StringComparison.Ordinal);
        end = end < 0 ? Text.Length : end;
        var line = Text[Position..end];
        Position = Math.Min(end + 1, Text.Length);
        return line;
    }

    /// <summary>Reads up to the given mark and moves past it, or to the end when it is missing.</summary>
    public string ReadUntil(string mark)
    {
        var end = Text.IndexOf(mark, Position, StringComparison.Ordinal);
        if (end < 0)
        {
            var rest = Text[Position..];
            Position = Text.Length;
            return rest;
        }

        var content = Text[Position..end];
        Position = end + mark.Length;
        return content;
    }

    /// <summary>Reads the content of a balanced pair that starts at the current position. Backslash escapes a character.</summary>
    public string ReadBalanced(char open, char close, bool skipStrings = false)
    {
        var start = Position + 1;
        var depth = 0;
        while (!AtEnd)
        {
            var c = Text[Position++];
            if (c == '\\')
            {
                Position++;
            }
            else if (skipStrings && c == '"')
            {
                SkipString();
            }
            else if (c == open)
            {
                depth++;
            }
            else if (c == close && --depth == 0)
            {
                return Text[start..(Position - 1)];
            }
        }

        Position = Text.Length;
        return start < Text.Length ? Text[start..] : string.Empty;
    }

    public string ReadWord(Func<char, bool> isPart)
    {
        var start = Position;
        while (!AtEnd && isPart(Current))
        {
            Position++;
        }

        return Text[start..Position];
    }

    private void SkipString()
    {
        while (!AtEnd)
        {
            var c = Text[Position++];
            if (c == '\\')
            {
                Position++;
            }
            else if (c == '"')
            {
                return;
            }
        }
    }
}
