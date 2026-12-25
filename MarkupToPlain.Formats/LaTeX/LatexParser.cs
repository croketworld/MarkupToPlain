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

namespace MarkupToPlain.Formats.LaTeX;

/// <summary>Reads the text and structure of a LaTeX document without running its macros.</summary>
internal sealed partial class LatexParser
{
    private static readonly Dictionary<string, int> Sections = new(StringComparer.Ordinal)
    {
        ["part"] = 1, ["chapter"] = 1, ["section"] = 1, ["subsection"] = 2, ["subsubsection"] = 3, ["paragraph"] = 4, ["subparagraph"] = 5,
        ["frametitle"] = 2, ["framesubtitle"] = 3
    };

    /// <summary>Commands that produce no text, with the number of arguments to skip.</summary>
    private static readonly Dictionary<string, int> Silent = new(StringComparer.Ordinal)
    {
        ["label"] = 1, ["index"] = 1, ["vspace"] = 1, ["hspace"] = 1, ["setlength"] = 2, ["addtolength"] = 2, ["setcounter"] = 2, ["addtocounter"] = 2,
        ["pagestyle"] = 1, ["thispagestyle"] = 1, ["pagenumbering"] = 1, ["bibliographystyle"] = 1, ["bibliography"] = 1, ["hypersetup"] = 1,
        ["usepackage"] = 1, ["documentclass"] = 1, ["newcommand"] = 2, ["renewcommand"] = 2, ["providecommand"] = 2, ["newenvironment"] = 3,
        ["renewenvironment"] = 3, ["newtheorem"] = 2, ["DeclareMathOperator"] = 2, ["definecolor"] = 3, ["color"] = 1, ["rule"] = 2, ["cline"] = 1,
        ["cmidrule"] = 1, ["noalign"] = 1, ["arraystretch"] = 0, ["selectlanguage"] = 1, ["geometry"] = 1, ["date"] = 1, ["graphicspath"] = 1,
        ["phantom"] = 1, ["hphantom"] = 1, ["vphantom"] = 1, ["fontsize"] = 2, ["addcontentsline"] = 3, ["input@path"] = 1, ["nocite"] = 1,
        ["captionsetup"] = 1, ["markboth"] = 2, ["markright"] = 1, ["pdfbookmark"] = 2, ["hyphenation"] = 1, ["usetikzlibrary"] = 1, ["lstset"] = 1
    };

    private static readonly HashSet<string> SilentWords = new(StringComparer.Ordinal)
    {
        "noindent", "indent", "centering", "raggedright", "raggedleft", "newpage", "clearpage", "cleardoublepage", "pagebreak", "nopagebreak", "tableofcontents",
        "listoffigures", "listoftables", "bigskip", "medskip", "smallskip", "par", "tightlist", "phantomsection", "protect", "relax", "toprule", "midrule",
        "bottomrule", "hline", "endhead", "endfirsthead", "endfoot", "endlastfoot", "tabularnewline", "appendix", "frontmatter", "mainmatter", "backmatter", "tiny",
        "scriptsize", "footnotesize", "small", "normalsize", "large", "Large", "LARGE", "huge", "Huge", "bfseries", "itshape", "ttfamily", "sffamily", "rmfamily",
        "mdseries", "upshape", "normalfont", "bf", "it", "tt", "em", "rm", "sf", "sc", "hfill", "vfill", "linebreak", "sloppy", "fussy", "onecolumn", "twocolumn",
        "strut", "allowbreak", "makeatletter", "makeatother", "pause", "titlepage", "leavevmode", "ignorespaces", "unskip", "displaystyle", "null"
    };

    private static readonly Dictionary<string, string> Symbols = new(StringComparer.Ordinal)
    {
        ["ldots"] = "…", ["dots"] = "…", ["textellipsis"] = "…", ["textbackslash"] = "\\", ["textasciitilde"] = "~", ["textasciicircum"] = "^", ["euro"] = "€",
        ["texteuro"] = "€", ["EUR"] = "€", ["pounds"] = "£", ["copyright"] = "©", ["textcopyright"] = "©", ["textregistered"] = "®", ["texttrademark"] = "™",
        ["S"] = "§", ["P"] = "¶", ["dag"] = "†", ["ddag"] = "‡", ["textdegree"] = "°", ["degree"] = "°", ["guillemotleft"] = "«", ["guillemotright"] = "»",
        ["guillemetleft"] = "«", ["guillemetright"] = "»", ["flqq"] = "«", ["frqq"] = "»", ["textquotedblleft"] = "“", ["textquotedblright"] = "”",
        ["textquoteleft"] = "‘", ["textquoteright"] = "’", ["textquotesingle"] = "'", ["textquotedbl"] = "\"", ["textendash"] = "–", ["textemdash"] = "—",
        ["textbar"] = "|", ["textless"] = "<", ["textgreater"] = ">", ["textasciigrave"] = "`", ["textbullet"] = "•", ["textordfeminine"] = "ª",
        ["textordmasculine"] = "º", ["textexclamdown"] = "¡", ["textquestiondown"] = "¿", ["LaTeX"] = "LaTeX", ["TeX"] = "TeX", ["ss"] = "ß", ["ae"] = "æ",
        ["AE"] = "Æ", ["oe"] = "œ", ["OE"] = "Œ", ["o"] = "ø", ["O"] = "Ø", ["aa"] = "å", ["AA"] = "Å", ["l"] = "ł", ["L"] = "Ł", ["i"] = "i", ["j"] = "j",
        ["quad"] = " ", ["qquad"] = " ", ["space"] = " ", ["enspace"] = " ", ["thinspace"] = " ", ["today"] = string.Empty, ["lbrace"] = "{", ["rbrace"] = "}",
        ["textunderscore"] = "_", ["slash"] = "/", ["newline"] = " ", ["nobreakspace"] = " "
    };

    private static readonly Dictionary<char, char> Accents = new()
    {
        ['\''] = '\u0301', ['`'] = '\u0300', ['^'] = '\u0302', ['~'] = '\u0303', ['"'] = '\u0308', ['='] = '\u0304', ['.'] = '\u0307',
        ['c'] = '\u0327', ['v'] = '\u030C', ['u'] = '\u0306', ['H'] = '\u030B', ['r'] = '\u030A', ['k'] = '\u0328'
    };

    private readonly LineMarkupContext _context;
    private readonly TextScanner _in;
    private readonly FlowBuilder _out = new();

    private LatexParser(LineMarkupContext context, string text)
    {
        _context = context;
        _in = new TextScanner(text);
    }

    public static List<BlockNode> ParseDocument(LineMarkupContext context, string text)
    {
        const string Begin = "\\begin{document}";
        var start = text.IndexOf(Begin, StringComparison.Ordinal);
        if (start < 0)
        {
            return new LatexParser(context, text).Run().Finish();
        }

        // The preamble only gives the title and the author.
        var preamble = StripComments(text[..start]);
        ReadPreambleValue(preamble, "\\title{", value => context.Title = PlainText(context, value));
        ReadPreambleValue(preamble, "\\author{", value => context.Author = PlainText(context, value));
        var end = text.IndexOf("\\end{document}", start, StringComparison.Ordinal);
        var body = text[(start + Begin.Length)..(end < 0 ? text.Length : end)];
        return new LatexParser(context, body).Run().Finish();
    }

    private static void ReadPreambleValue(string preamble, string command, Action<string> store)
    {
        var at = preamble.IndexOf(command, StringComparison.Ordinal);
        if (at >= 0)
        {
            store(new TextScanner(preamble) { Position = at + command.Length - 1 }.ReadBalanced('{', '}'));
        }
    }

    private static string StripComments(string text) => CommentPattern().Replace(text, string.Empty);

    private static string PlainText(LineMarkupContext context, string text) =>
        string.Concat(new LatexParser(context, text.Replace("\\and", ", ", StringComparison.Ordinal)).Run().FinishInline().Select(PlainText)).Trim();

    private static string PlainText(InlineNode inline) =>
        inline switch
        {
            TextRunNode text => text.Text,
            CodeSpanNode code => code.Code,
            InlineMathNode math => math.Expression,
            LineBreakNode => " ",
            _ => string.Concat(inline.EnumerateChildren().OfType<InlineNode>().Select(PlainText))
        };

    private FlowBuilder Nested(string text)
    {
        if (!_context.CanNest)
        {
            var flat = new FlowBuilder();
            flat.Append(text);
            return flat;
        }

        _context.Depth++;
        var flow = new LatexParser(_context, text).Run();
        _context.Depth--;
        return flow;
    }

    private List<InlineNode> Inline(string text) => Nested(text).FinishInline();

    private List<BlockNode> Blocks(string text) => Nested(text).Finish();

    private FlowBuilder Run()
    {
        while (!_in.AtEnd)
        {
            ReadNext();
        }

        return _out;
    }

    private void ReadNext()
    {
        switch (_in.Current)
        {
            case '%':
                _in.ReadLine();
                _in.SkipSpaces();
                break;
            case '\\':
                ReadCommand();
                break;
            case '{':
                ReadGroup();
                break;
            case '}':
                _in.Position++;
                break;
            case '$':
                ReadMath();
                break;
            case '\n':
                ReadLineEnd();
                break;
            default:
                ReadCharacter();
                break;
        }
    }

    private void ReadGroup()
    {
        var content = _in.ReadBalanced('{', '}');
        if (OldStylePattern().Match(content) is { Success: true } style)
        {
            var inlines = Inline(content[style.Length..]);
            _out.Append(style.Groups["bold"].Success ? new StrongNode(inlines) : new EmphasisNode(inlines));
            return;
        }

        _out.Merge(Nested(content));
    }

    private void ReadMath()
    {
        if (_in.Peek() == '$')
        {
            _in.Position += 2;
            AddDisplayMath(_in.ReadUntil("$$"));
            return;
        }

        _in.Position++;
        _out.Append(new InlineMathNode(_in.ReadUntil("$").Trim()));
    }

    private void AddDisplayMath(string expression)
    {
        var clean = SpacePattern().Replace(expression, " ").Trim();
        if (clean.Length > 0)
        {
            _out.AddBlock(new ParagraphNode([new InlineMathNode(clean)]));
        }
    }

    private void ReadLineEnd()
    {
        _in.Position++;
        _in.SkipSpaces();
        if (_in.Current == '\n')
        {
            _in.SkipWhiteSpace();
            _out.FlushParagraph();
            return;
        }

        _out.Append(' ');
    }

    private void ReadCharacter()
    {
        foreach (var (mark, text) in (ReadOnlySpan<(string, string)>)[("---", "—"), ("--", "–"), ("``", "“"), ("''", "”"), ("`", "‘"), ("'", "’"), ("~", " "), ("&", " ")])
        {
            if (_in.StartsWith(mark))
            {
                _out.Append(text);
                _in.Position += mark.Length;
                return;
            }
        }

        _out.Append(_in.Current);
        _in.Position++;
    }

    private void ReadCommand()
    {
        _in.Position++;
        var c = _in.Current;
        if (!char.IsAsciiLetter(c))
        {
            _in.Position++;
            ReadSymbolCommand(c);
            return;
        }

        var name = _in.ReadWord(static x => char.IsAsciiLetter(x) || x == '@');
        if (_in.Current == '*')
        {
            _in.Position++;
        }

        if (name.Length == 1 && Accents.TryGetValue(name[0], out var accent) && _in.Current is '{' or ' ')
        {
            AppendAccent(accent);
            return;
        }

        Execute(name);
    }

    private void ReadSymbolCommand(char c)
    {
        switch (c)
        {
            case '\\':
                SkipOptional();
                _out.Append(new LineBreakNode(isHard: true));
                break;
            case '(':
                _out.Append(new InlineMathNode(_in.ReadUntil("\\)").Trim()));
                break;
            case '[':
                AddDisplayMath(_in.ReadUntil("\\]"));
                break;
            case '-' or '/' or '@' or '\0' or '!':
                break;
            case ' ' or ',' or ';' or ':' or '\n':
                _out.Append(' ');
                break;
            case var _ when Accents.TryGetValue(c, out var accent):
                AppendAccent(accent);
                break;
            default:
                _out.Append(c);
                break;
        }
    }

    private void AppendAccent(char accent)
    {
        _in.SkipSpaces();
        string letter;
        if (_in.Current == '{')
        {
            letter = _in.ReadBalanced('{', '}').TrimStart('\\');
        }
        else
        {
            _in.Position += _in.Current == '\\' ? 1 : 0;
            letter = _in.Current == '\0' ? string.Empty : _in.Current.ToString();
            _in.Position++;
        }

        _out.Append(letter.Length == 0 ? string.Empty : string.Concat(letter[..1], accent, letter[1..]).Normalize());
    }

    private void Execute(string name)
    {
        if (Sections.TryGetValue(name, out var level))
        {
            SkipOptional();
            _out.AddBlock(new HeadingNode(level, Inline(ReadArgument())));
        }
        else if (Symbols.TryGetValue(name, out var symbol))
        {
            _out.Append(symbol);
            SkipEmptyGroupOrSpace();
        }
        else if (SilentWords.Contains(name))
        {
            SkipEmptyGroupOrSpace();
            SkipOptional();
            FlushOnParagraphCommand(name);
        }
        else if (Silent.TryGetValue(name, out var count))
        {
            SkipArguments(count);
        }
        else
        {
            ExecuteContentCommand(name);
        }
    }

    private void FlushOnParagraphCommand(string name)
    {
        if (name is "par" or "newpage" or "clearpage" or "bigskip" or "medskip" or "smallskip")
        {
            _out.FlushParagraph();
        }
    }

    private void ExecuteContentCommand(string name)
    {
        switch (name)
        {
            case "begin":
                ReadEnvironment(ReadArgument());
                break;
            case "end":
                ReadArgument();
                break;
            case "title":
                _context.Title ??= PlainText(_context, ReadArgument());
                break;
            case "author":
                SkipOptional();
                _context.Author ??= PlainText(_context, ReadArgument());
                break;
            case "maketitle":
                AddTitle();
                break;
            case "input" or "include" or "includeonly" or "import" or "subfile":
                _context.IgnoredExternalContent++;
                ReadArgument();
                break;
            case "def" or "let" or "gdef" or "edef":
                SkipDefinition();
                break;
            case "caption":
                SkipOptional();
                _out.AddBlock(new ParagraphNode(Inline(ReadArgument())));
                break;
            default:
                ExecuteInlineCommand(name);
                break;
        }
    }

    private void ExecuteInlineCommand(string name)
    {
        switch (name)
        {
            case "textbf" or "textsc" or "mathbf":
                _out.Append(new StrongNode(Inline(ReadArgument())));
                break;
            case "emph" or "textit" or "textsl":
                _out.Append(new EmphasisNode(Inline(ReadArgument())));
                break;
            case "texttt" or "lstinline" or "code":
                SkipOptional();
                _out.Append(new CodeSpanNode(PlainText(_context, ReadArgument())));
                break;
            case "verb":
                ReadVerb();
                break;
            case "href":
                SkipOptional();
                var target = UnescapeUrl(ReadArgument());
                _out.Append(new LinkNode(target, Inline(ReadArgument())));
                break;
            case "url" or "nolinkurl" or "path":
                var url = UnescapeUrl(ReadArgument());
                _out.Append(new LinkNode(url, [new TextRunNode(url)]));
                break;
            case "footnote" or "footnotetext" or "thanks":
                SkipOptional();
                _out.Append(_context.AddInlineNote(Blocks(ReadArgument())));
                break;
            case "includegraphics":
                SkipOptional();
                _out.Append(new ImageNode(ReadArgument()));
                break;
            case "ref" or "eqref" or "pageref" or "autoref" or "cref" or "Cref" or "cite" or "citep" or "citet" or "parencite" or "textcite":
                SkipOptional();
                SkipOptional();
                _out.Append(string.Concat("[", ReadArgument(), "]"));
                break;
            default:
                ExecuteWrapper(name);
                break;
        }
    }

    /// <summary>Commands whose last argument is ordinary text; anything unknown keeps its text and is counted.</summary>
    private void ExecuteWrapper(string name)
    {
        var skipped = name switch
        {
            "textcolor" or "colorbox" or "hypertarget" or "hyperlink" or "raisebox" or "scalebox" or "resizebox" or "foreignlanguage" or "parbox" => 1,
            "multicolumn" or "multirow" => 2,
            "text" or "textrm" or "textsf" or "textup" or "textnormal" or "textmd" or "underline" or "uline" or "ul" or "mbox" or "fbox" or "makebox"
                or "framebox" or "sout" or "st" or "textsuperscript" or "textsubscript" or "MakeUppercase" or "uppercase" or "enquote" or "ensuremath" or "hl" => 0,
            _ => -1
        };
        if (skipped < 0)
        {
            _context.UnknownCommands++;
            SkipOptional();
            return;
        }

        SkipOptional();
        for (var i = 0; i < skipped; i++)
        {
            ReadArgument();
        }

        SkipOptional();
        if (name == "enquote")
        {
            _out.Append('“');
        }

        _out.Merge(Nested(ReadArgument()));
        if (name == "enquote")
        {
            _out.Append('”');
        }
    }

    private void AddTitle()
    {
        if (!string.IsNullOrEmpty(_context.Title))
        {
            _out.AddBlock(new HeadingNode(1, [new TextRunNode(_context.Title)]));
        }

        if (!string.IsNullOrEmpty(_context.Author))
        {
            _out.AddBlock(new ParagraphNode([new TextRunNode(_context.Author)]));
        }
    }

    private void ReadVerb()
    {
        var mark = _in.Current;
        _in.Position++;
        _out.Append(new CodeSpanNode(_in.ReadUntil(mark.ToString())));
    }

    private static string UnescapeUrl(string url) => UrlEscapePattern().Replace(url, "$1");

    private void SkipDefinition()
    {
        _in.ReadWord(static c => c is not ('{' or '\n'));
        if (_in.Current == '{')
        {
            _in.ReadBalanced('{', '}');
        }
    }

    private void SkipArguments(int count)
    {
        SkipOptional();
        if (_in.Current == '(')
        {
            _in.ReadBalanced('(', ')');
        }

        for (var i = 0; i < count; i++)
        {
            ReadArgument();
            SkipOptional();
        }
    }

    private void SkipOptional()
    {
        if (_in.Current == '[')
        {
            _in.ReadBalanced('[', ']');
        }
    }

    private void SkipEmptyGroupOrSpace()
    {
        if (_in.StartsWith("{}"))
        {
            _in.Position += 2;
        }
        else if (_in.Current == ' ')
        {
            _in.Position++;
        }
    }

    private string ReadArgument()
    {
        var start = _in.Position;
        _in.SkipWhiteSpace();
        if (_in.Current == '{')
        {
            return _in.ReadBalanced('{', '}');
        }

        if (_in.Current == '\\')
        {
            _in.Position++;
            return string.Concat("\\", _in.ReadWord(char.IsAsciiLetter));
        }

        _in.Position = start;
        return string.Empty;
    }

    [GeneratedRegex(@"(?<!\\)%.*$", RegexOptions.Multiline)]
    private static partial Regex CommentPattern();

    [GeneratedRegex(@"^\s*\\(?:(?<bold>bf|bfseries)|it|itshape|em|sl)\b\s*")]
    private static partial Regex OldStylePattern();

    [GeneratedRegex(@"\s+")]
    private static partial Regex SpacePattern();

    [GeneratedRegex(@"\\([%#&_~{}$^])")]
    private static partial Regex UrlEscapePattern();
}