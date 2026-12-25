using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace MarkupToPlain.Formats.Rtf;

/// <summary>The font table: which fonts are fixed-width and which alphabet their bytes use.</summary>
internal sealed class RtfFonts
{
    private static readonly string[] FixedNames = ["Courier", "Consolas", "Mono", "Menlo", "Cascadia Code", "Fira Code"];

    private readonly Dictionary<int, Font> _fonts = [];
    private Encoding _defaultEncoding = GetEncoding(1252);

    public int Default { get; set; }

    public Font this[int number] => _fonts.TryGetValue(number, out var font) ? font : _fonts[number] = new Font();

    public void SetDefaultEncoding(int codePage) => _defaultEncoding = GetEncoding(codePage);

    /// <summary>A document written entirely in a fixed-width font does not consist of code.</summary>
    public bool IsCode(int number) => IsFixed(number) && !IsFixed(Default);

    public string Decode(List<byte> bytes, int font)
    {
        var encoding = _fonts.TryGetValue(font, out var found) ? found.Encoding ?? _defaultEncoding : _defaultEncoding;
        return encoding.GetString([.. bytes]);
    }

    public static Encoding? GetCharsetEncoding(int charset) =>
        charset switch
        {
            0 => GetEncoding(1252),
            77 => GetEncoding(10000),
            128 => GetEncoding(932),
            129 => GetEncoding(949),
            134 => GetEncoding(936),
            136 => GetEncoding(950),
            161 => GetEncoding(1253),
            162 => GetEncoding(1254),
            163 => GetEncoding(1258),
            177 => GetEncoding(1255),
            178 => GetEncoding(1256),
            186 => GetEncoding(1257),
            204 => GetEncoding(1251),
            222 => GetEncoding(874),
            238 => GetEncoding(1250),
            254 => GetEncoding(437),
            _ => null
        };

    private bool IsFixed(int number) =>
        _fonts.TryGetValue(number, out var font) &&
        (font.IsFixed || Array.Exists(FixedNames, name => font.Name.ToString().Contains(name, StringComparison.OrdinalIgnoreCase)));

    private static Encoding GetEncoding(int codePage)
    {
        try
        {
            return CodePagesEncodingProvider.Instance.GetEncoding(codePage) ?? Encoding.GetEncoding(codePage);
        }
        catch (Exception error) when (error is ArgumentException or NotSupportedException)
        {
            return CodePagesEncodingProvider.Instance.GetEncoding(1252) ?? Encoding.Latin1;
        }
    }

    internal sealed class Font
    {
        public bool IsFixed { get; set; }

        public Encoding? Encoding { get; set; }

        public StringBuilder Name { get; } = new();
    }
}