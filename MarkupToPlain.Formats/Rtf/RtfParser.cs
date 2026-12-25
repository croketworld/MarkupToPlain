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
using MarkupToPlain.Core.Formats;
using MarkupToPlain.Formats.Common;

namespace MarkupToPlain.Formats.Rtf;

/// <summary>Reads an RTF file as groups that inherit their properties, as the specification describes.</summary>
internal sealed partial class RtfParser
{
    private readonly string _rtf;
    private readonly ConversionOptions _options;
    private readonly RtfFonts _fonts = new();
    private readonly Dictionary<int, Style> _styles = [];
    private readonly Stack<State> _outer = new();
    private readonly List<byte> _bytes = [];
    private readonly RtfStory _body = new();
    private readonly StringBuilder _title = new();
    private readonly StringBuilder _author = new();
    private readonly List<FootnoteNode> _footnotes = [];
    private readonly List<EndnoteNode> _endnotes = [];
    private State _state;
    private int _index;
    private int _skip;
    private int _hidden;
    private int _deleted;
    private int _pictures;

    public RtfParser(string rtf, ConversionOptions options)
    {
        _rtf = rtf;
        _options = options;
        _state = new State { Story = _body, UnicodeSkip = 1, Outline = -1 };
    }

    private enum Target
    {
        Body,
        Container,
        Capture,
        Fonts,
        Styles,
        Skip
    }

    public FormatReadResult Read(FormatIdentifier format)
    {
        while (_index < _rtf.Length)
        {
            var character = _rtf[_index];
            if (character == '{')
            {
                FlushBytes();
                if (_outer.Count >= _options.MaxDepth)
                {
                    return new FormatReadResult(null, [new Diagnostic(DiagnosticCodes.DepthLimitExceeded, DiagnosticSeverity.Error, $"RTF group nesting exceeded MaxDepth ({_options.MaxDepth}).")]);
                }

                _outer.Push(_state);
                _state = _state with { OnClose = null, IsOptional = false };
                _skip = 0;
                _index++;
            }
            else if (character == '}')
            {
                FlushBytes();
                CloseGroup();
                _skip = 0;
                _index++;
            }
            else if (character == '\\')
            {
                ReadControl();
            }
            else
            {
                ReadPlainText();
            }
        }

        FlushBytes();
        while (_outer.Count > 0)
        {
            CloseGroup();
        }

        var metadata = new DocumentMetadata(Clean(_title), Clean(_author), sourceFormat: format);
        return new FormatReadResult(new Document(_body.Finish(), metadata, _footnotes, _endnotes), [], Losses());
    }

    private static string? Clean(StringBuilder text) => string.IsNullOrWhiteSpace(text.ToString()) ? null : text.ToString().Trim();

    private List<LossItem> Losses()
    {
        var losses = new List<LossItem>();
        if (_hidden > 0)
        {
            losses.Add(new LossItem("HiddenText", "Hidden text omitted because IncludeHiddenContent is false.", _hidden));
        }

        if (_deleted > 0)
        {
            losses.Add(new LossItem("TrackedDeletions", "Text deleted with change tracking is left out; inserted text is kept.", _deleted));
        }

        if (_pictures > 0)
        {
            losses.Add(new LossItem("Images", "Pictures have no text of their own and are left out.", _pictures));
        }

        return losses;
    }

    private void CloseGroup()
    {
        if (_outer.Count > 0)
        {
            var closing = _state;
            _state = _outer.Pop();
            closing.OnClose?.Invoke();
        }
    }

    private void ReadPlainText()
    {
        var end = _rtf.AsSpan(_index).IndexOfAny("\\{}\r\n");
        if (end == 0)
        {
            _index++;
            return;
        }

        var length = end < 0 ? _rtf.Length - _index : end;
        var ignored = Math.Min(_skip, length);
        _skip -= ignored;
        if (length > ignored)
        {
            FlushBytes();
            AddText(_rtf.Substring(_index + ignored, length - ignored));
        }

        _index += length;
    }

    private void ReadControl()
    {
        _index++;
        if (_index >= _rtf.Length)
        {
            return;
        }

        if (!char.IsAsciiLetter(_rtf[_index]))
        {
            ReadSymbol(_rtf[_index++]);
            return;
        }

        var start = _index;
        while (_index < _rtf.Length && char.IsAsciiLetter(_rtf[_index]))
        {
            _index++;
        }

        var word = _rtf[start.._index];
        var number = ReadNumber();
        if (_index < _rtf.Length && _rtf[_index] == ' ')
        {
            _index++;
        }

        FlushBytes();
        if (word == "bin")
        {
            _index = Math.Min(_rtf.Length, _index + Math.Max(0, number ?? 0));
        }
        else if (_skip > 0)
        {
            _skip--;
        }
        else if (_state.Target != Target.Skip)
        {
            Apply(word, number);
            _state.IsOptional = false;
        }
    }

    private int? ReadNumber()
    {
        var start = _index;
        if (_index < _rtf.Length && _rtf[_index] == '-')
        {
            _index++;
        }

        while (_index < _rtf.Length && char.IsAsciiDigit(_rtf[_index]))
        {
            _index++;
        }

        if (int.TryParse(_rtf.AsSpan(start, _index - start), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number))
        {
            return number;
        }

        _index = start;
        return null;
    }

    private void ReadSymbol(char symbol)
    {
        if (symbol == '\'')
        {
            var isByte = byte.TryParse(_rtf.AsSpan(_index, Math.Min(2, _rtf.Length - _index)), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var value);
            _index = Math.Min(_rtf.Length, _index + 2);
            if (_skip > 0)
            {
                _skip--;
            }
            else if (isByte)
            {
                _bytes.Add(value);
            }

            return;
        }

        FlushBytes();
        if (_skip > 0)
        {
            _skip--;
            return;
        }

        switch (symbol)
        {
            case '*':
                _state.IsOptional = true;
                break;
            case '~':
                AddText("\u00A0");
                break;
            case '_':
                AddText("-");
                break;
            case '\\' or '{' or '}':
                AddText(symbol.ToString());
                break;
            case '\r' or '\n':
                EndParagraph();
                break;
        }
    }

    private void FlushBytes()
    {
        if (_bytes.Count > 0)
        {
            AddText(_fonts.Decode(_bytes, _state.Font));
            _bytes.Clear();
        }
    }

    private void AddText(string text)
    {
        switch (_state.Target)
        {
            case Target.Capture:
                _state.Capture?.Append(text);
                break;
            case Target.Fonts:
                _fonts[_state.Font].Name.Append(text);
                break;
            case Target.Styles:
                StyleOf(_state.StyleNumber).Name.Append(text);
                break;
            case Target.Body when _state.IsDeleted:
                _deleted++;
                break;
            case Target.Body when _state.IsHidden && !_options.IncludeHiddenContent:
                _hidden++;
                break;
            case Target.Body:
                var style = _state.Style with { Code = _fonts.IsCode(_state.Font) };
                _state.Story.Add(_state.Script == 0 ? text : ScriptText.Convert(text, _state.Script > 0), style);
                break;
        }
    }

    private Style StyleOf(int number) => _styles.TryGetValue(number, out var style) ? style : _styles[number] = new Style();

    private void EndParagraph()
    {
        if (_state.Target != Target.Body)
        {
            return;
        }

        _styles.TryGetValue(_state.StyleNumber, out var style);
        var outline = _state.Outline >= 0 ? _state.Outline : style?.Outline ?? -1;
        var name = style?.Name.ToString().TrimEnd(';').Trim() ?? string.Empty;
        var heading = outline is >= 0 and < 9 ? outline + 1 : name.Equals("Title", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        _state.Story.EndParagraph(new RtfParagraph(
            heading,
            name.Contains("quot", StringComparison.OrdinalIgnoreCase) || name.Equals("Block Text", StringComparison.OrdinalIgnoreCase),
            name.StartsWith("Preformatted", StringComparison.OrdinalIgnoreCase) || name.Equals("Source Code", StringComparison.OrdinalIgnoreCase),
            _state.InTable,
            _state.ListLevel >= 0 ? _state.ListLevel : Math.Max(0, _state.Indent)));
    }

    private sealed class Style
    {
        public int Outline { get; set; } = -1;

        public StringBuilder Name { get; } = new();
    }

    /// <summary>The properties that a group inherits from the one around it.</summary>
    private sealed record State
    {
        public required RtfStory Story { get; set; }

        public Target Target { get; set; }

        public StringBuilder? Capture { get; set; }

        /// <summary>Gets or sets the instruction of the field being read, such as a hyperlink.</summary>
        public StringBuilder? Field { get; set; }

        public Action? OnClose { get; set; }

        /// <summary>Gets or sets what to do when the note being read says that it goes at the end of the document.</summary>
        public Action? OnEndnote { get; set; }

        /// <summary>Gets or sets whether the group may be ignored by programs that do not know it.</summary>
        public bool IsOptional { get; set; }

        public int UnicodeSkip { get; set; }

        public RunStyle Style { get; set; }

        public int Script { get; set; }

        public bool IsHidden { get; set; }

        public bool IsDeleted { get; set; }

        public int Font { get; set; }

        public int StyleNumber { get; set; }

        public int Outline { get; set; }

        public bool InTable { get; set; }

        public int ListLevel { get; set; } = -1;

        public int Indent { get; set; }

        public int FirstLine { get; set; }
    }
}