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
using MarkupToPlain.Formats.Common;

namespace MarkupToPlain.Formats.Rtf;

/// <content>What each control word of RTF does.</content>
internal sealed partial class RtfParser
{
    private static readonly HashSet<string> Skipped = new(StringComparer.Ordinal)
    {
        "colortbl", "header", "headerl", "headerr", "headerf", "footer", "footerl", "footerr", "footerf", "listtable", "listoverridetable",
        "revtbl", "rsidtbl", "generator", "sp", "shprslt", "nonshppict", "nonesttables", "nesttableprops", "tc", "xe", "template", "filetbl",
        "mmathPict", "objdata", "objclass", "objname", "stylerestrictions", "company", "operator", "keywords", "doccomm", "subject", "category", "manager"
    };

    private static readonly Dictionary<string, string> Characters = new(StringComparer.Ordinal)
    {
        ["emdash"] = "—", ["endash"] = "–", ["lquote"] = "‘", ["rquote"] = "’", ["ldblquote"] = "“", ["rdblquote"] = "”",
        ["bullet"] = "•", ["emspace"] = " ", ["enspace"] = " ", ["qmspace"] = " ", ["msup"] = "^", ["msub"] = "_", ["mden"] = "/"
    };

    private void Apply(string word, int? number)
    {
        if (Skipped.Contains(word))
        {
            _state.Target = Target.Skip;
            return;
        }

        if (Characters.TryGetValue(word, out var text))
        {
            AddText(text);
            return;
        }

        if (ApplyDestination(word) || ApplyText(word, number) || ApplyParagraph(word, number) || ApplyCharacter(word, number) || ApplyTable(word, number))
        {
            return;
        }

        if (_state.IsOptional)
        {
            _state.Target = Target.Skip;
        }
    }

    private bool ApplyDestination(string word)
    {
        switch (word)
        {
            case "fonttbl":
                _state.Target = Target.Fonts;
                return true;
            case "stylesheet":
                _state.Target = Target.Styles;
                _state.StyleNumber = 0;
                return true;
            case "info" or "object" or "shp" or "shpinst" or "shpgrp" or "do" or "upr":
                _state.Target = Target.Container;
                return true;
            case "ud" or "result" or "moMath" or "mmath":
                _state.Target = Target.Body;
                return true;
            case "title" when _state.Target == Target.Container:
                Capture(_title);
                return true;
            case "author" when _state.Target == Target.Container:
                Capture(_author);
                return true;
            case "pict":
                _pictures++;
                _state.Target = Target.Skip;
                return true;
            case "listtext" or "pntext":
                var marker = Capture(new StringBuilder());
                var story = _state.Story;
                _state.OnClose = () => story.SetMarker(marker.ToString());
                return true;
            case "field":
                _state.Field = new StringBuilder();
                return true;
            case "fldinst" when _state.Field is not null:
                Capture(_state.Field);
                return true;
            case "fldrslt":
                _state.Style = _state.Style with { Link = ReadLink(_state.Field) ?? _state.Style.Link };
                return true;
            case "footnote":
                OpenNote();
                return true;
            case "shptxt" or "dptxbxtext":
                OpenTextBox();
                return true;
            default:
                return false;
        }
    }

    private StringBuilder Capture(StringBuilder target)
    {
        _state.Target = Target.Capture;
        _state.Capture = target;
        return target;
    }

    private static string? ReadLink(StringBuilder? instruction)
    {
        var match = HyperlinkPattern().Match(instruction?.ToString() ?? string.Empty);
        return match.Success ? match.Groups["target"].Value : null;
    }

    private void OpenNote()
    {
        var label = (_footnotes.Count + _endnotes.Count + 1).ToString(CultureInfo.InvariantCulture);
        _state.Story.Text.Add(NoteReference.Create(label));
        var note = new RtfStory();
        var isEndnote = false;
        var index = _footnotes.Count;
        _footnotes.Add(new FootnoteNode(label, []));
        OpenStory(note);
        _state.OnEndnote = () => isEndnote = true;
        _state.OnClose = () =>
        {
            var blocks = note.Finish();
            if (isEndnote)
            {
                _footnotes.RemoveAt(index);
                _endnotes.Add(new EndnoteNode(label, blocks));
            }
            else
            {
                _footnotes[index] = new FootnoteNode(label, blocks);
            }
        };
    }

    private void OpenTextBox()
    {
        var anchor = _state.Story;
        var box = new RtfStory();
        OpenStory(box);
        _state.OnClose = () => anchor.Floating.AddRange(box.Finish());
    }

    private void OpenStory(RtfStory story)
    {
        _state.Story = story;
        _state.Target = Target.Body;
        _state.Field = null;
        ResetParagraph();
        ResetCharacters();
        _state.Style = default;
    }

    private bool ApplyText(string word, int? number)
    {
        switch (word)
        {
            case "u":
                var code = number ?? 0;
                AddText(((char)(code < 0 ? code + 65536 : code)).ToString());
                _skip = _state.UnicodeSkip;
                return true;
            case "uc":
                _state.UnicodeSkip = Math.Clamp(number ?? 1, 0, 16);
                return true;
            case "tab" when _state.Target != Target.Body:
                AddText("\t");
                return true;
            case "tab":
                if (_state.FirstLine >= 0 || !_state.Story.TryTakeTypedMarker())
                {
                    AddText(_fonts.IsCode(_state.Font) ? "\t" : " ");
                }

                return true;
            case "line" or "softline" when _state.Target == Target.Body:
                _state.Story.Text.Add(new LineBreakNode(isHard: true));
                return true;
            case "par" or "sect" or "page" or "nestcell":
                EndParagraph();
                return true;
            case "ansicpg":
                _fonts.SetDefaultEncoding(number ?? 1252);
                return true;
            case "mac":
                _fonts.SetDefaultEncoding(10000);
                return true;
            case "pc":
                _fonts.SetDefaultEncoding(437);
                return true;
            case "pca":
                _fonts.SetDefaultEncoding(850);
                return true;
            case "ftnalt":
                _state.OnEndnote?.Invoke();
                return true;
            default:
                return false;
        }
    }

    private bool ApplyParagraph(string word, int? number)
    {
        switch (word)
        {
            case "pard":
                ResetParagraph();
                return true;
            case "s":
                _state.StyleNumber = number ?? 0;
                return true;
            case "cs" or "ds" or "ts" when _state.Target == Target.Styles:
                // Styles of letters and tables share the table with those of paragraphs, but not their numbers.
                _state.Target = Target.Container;
                return true;
            case "outlinelevel" when _state.Target == Target.Styles:
                StyleOf(_state.StyleNumber).Outline = number ?? 0;
                return true;
            case "outlinelevel":
                _state.Outline = number ?? 0;
                return true;
            case "ilvl":
                _state.ListLevel = Math.Clamp(number ?? 0, 0, 8);
                return true;
            case "li":
                _state.Indent = number ?? 0;
                return true;
            case "fi":
                _state.FirstLine = number ?? 0;
                return true;
            default:
                return false;
        }
    }

    private bool ApplyCharacter(string word, int? number)
    {
        var isOn = number != 0;
        switch (word)
        {
            case "plain":
                ResetCharacters();
                return true;
            case "b":
                _state.Style = _state.Style with { Bold = isOn };
                return true;
            case "i":
                _state.Style = _state.Style with { Italic = isOn };
                return true;
            case "super":
                _state.Script = isOn ? 1 : 0;
                return true;
            case "sub":
                _state.Script = isOn ? -1 : 0;
                return true;
            case "nosupersub":
                _state.Script = 0;
                return true;
            case "v":
                _state.IsHidden = isOn;
                return true;
            case "deleted":
                _state.IsDeleted = isOn;
                return true;
            case "f":
                _state.Font = number ?? 0;
                return true;
            case "deff":
                _fonts.Default = number ?? 0;
                _state.Font = _fonts.Default;
                return true;
            case "fmodern" when _state.Target == Target.Fonts:
                _fonts[_state.Font].IsFixed = true;
                return true;
            case "fcharset" when _state.Target == Target.Fonts:
                _fonts[_state.Font].Encoding = RtfFonts.GetCharsetEncoding(number ?? 0);
                return true;
            default:
                return false;
        }
    }

    private bool ApplyTable(string word, int? number)
    {
        switch (word)
        {
            case "intbl":
                _state.InTable = true;
                return true;
            case "itap":
                _state.InTable = number != 0;
                return true;
            case "trhdr":
                _state.Story.IsHeaderRow = true;
                return true;
            case "cell":
                _state.InTable = true;
                EndParagraph();
                _state.Story.EndCell();
                return true;
            case "row":
                _state.Story.EndRow();
                return true;
            default:
                return false;
        }
    }

    private void ResetParagraph()
    {
        _state.StyleNumber = 0;
        _state.Outline = -1;
        _state.InTable = false;
        _state.ListLevel = -1;
        _state.Indent = 0;
        _state.FirstLine = 0;
    }

    private void ResetCharacters()
    {
        _state.Style = new RunStyle(false, false, false, _state.Style.Link);
        _state.Script = 0;
        _state.IsHidden = false;
        _state.IsDeleted = false;
        _state.Font = _fonts.Default;
    }

    [GeneratedRegex("""HYPERLINK\s+"(?<target>[^"]+)""", RegexOptions.CultureInvariant)]
    private static partial Regex HyperlinkPattern();
}