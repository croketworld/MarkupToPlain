using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Formats;
using MarkupToPlain.Core.Text;
using MarkupToPlain.Formats.AsciiDoc;
using MarkupToPlain.Formats.BBCode;
using MarkupToPlain.Formats.DelimitedText;
using MarkupToPlain.Formats.Epub;
using MarkupToPlain.Formats.Html;
using MarkupToPlain.Formats.Ini;
using MarkupToPlain.Formats.Json;
using MarkupToPlain.Formats.LaTeX;
using MarkupToPlain.Formats.Markdown;
using MarkupToPlain.Formats.MathMl;
using MarkupToPlain.Formats.Mdx;
using MarkupToPlain.Formats.MediaWiki;
using MarkupToPlain.Formats.Ooxml.Presentation;
using MarkupToPlain.Formats.Ooxml.Spreadsheet;
using MarkupToPlain.Formats.Ooxml.Word;
using MarkupToPlain.Formats.OpenDocument.Drawing;
using MarkupToPlain.Formats.OpenDocument.Presentation;
using MarkupToPlain.Formats.OpenDocument.Spreadsheet;
using MarkupToPlain.Formats.OpenDocument.Text;
using MarkupToPlain.Formats.Org;
using MarkupToPlain.Formats.Pdf;
using MarkupToPlain.Formats.Properties;
using MarkupToPlain.Formats.ReStructuredText;
using MarkupToPlain.Formats.Rtf;
using MarkupToPlain.Formats.Subtitles;
using MarkupToPlain.Formats.Svg;
using MarkupToPlain.Formats.Textile;
using MarkupToPlain.Formats.Toml;
using MarkupToPlain.Formats.Typst;
using MarkupToPlain.Formats.Xml;
using MarkupToPlain.Formats.Xml.Vocabularies;
using MarkupToPlain.Formats.Yaml;

namespace MarkupToPlain.Formats;

/// <summary>Creates preconfigured format registries and conversion engines containing all built-in MarkupToPlain formats.</summary>
public static class FormatCatalog
{
    private const char CsvDelimiter = ',';
    private const char TsvDelimiter = '\t';

    /// <summary>Creates a <see cref="FormatRegistry"/> populated with all supported readers, writers, and validators.</summary>
    public static FormatRegistry CreateDefaultRegistry()
    {
        var registry = new FormatRegistry();

        // Plain Text
        registry.RegisterWriter(new PlainTextWriter());

        // HTML / XHTML / XML / SVG / MathML
        registry.RegisterReader(new HtmlFormatReader(HtmlFormatReader.HtmlDescriptor));
        registry.RegisterReader(new HtmlFormatReader(HtmlFormatReader.XhtmlDescriptor));
        registry.RegisterWriter(new HtmlFormatWriter());

        var xmlReader = new XmlFormatReader();
        registry.RegisterReader(xmlReader);
        registry.RegisterValidator(xmlReader);
        registry.RegisterWriter(new XmlFormatWriter());

        registry.RegisterReader(new SvgFormatReader());
        registry.RegisterReader(new MathMlFormatReader());

        // XML Document Vocabularies
        registry.RegisterReader(new XmlVocabularyReader(XmlVocabularyReader.DocBookDescriptor));
        registry.RegisterReader(new XmlVocabularyReader(XmlVocabularyReader.DitaDescriptor));
        registry.RegisterReader(new XmlVocabularyReader(XmlVocabularyReader.JatsDescriptor));
        registry.RegisterReader(new XmlVocabularyReader(XmlVocabularyReader.TeiDescriptor));
        registry.RegisterReader(new XmlVocabularyReader(XmlVocabularyReader.OpmlDescriptor));

        // Data & Config
        var jsonReader = new JsonFormatReader(JsonFormatReader.JsonDescriptor);
        registry.RegisterReader(jsonReader);
        registry.RegisterValidator(jsonReader);
        registry.RegisterReader(new JsonFormatReader(JsonFormatReader.JsonLinesDescriptor, isJsonLines: true));
        registry.RegisterReader(new JsonFormatReader(JsonFormatReader.JsoncDescriptor, allowComments: true));
        registry.RegisterWriter(new JsonFormatWriter(JsonFormatReader.JsonDescriptor));
        registry.RegisterWriter(new JsonFormatWriter(JsonFormatReader.JsonLinesDescriptor, isJsonLines: true));

        registry.RegisterReader(new YamlFormatReader());
        registry.RegisterWriter(new YamlFormatWriter());

        registry.RegisterReader(new DelimitedTextReader(DelimitedTextReader.CsvDescriptor, new DelimitedTextOptions { Delimiter = CsvDelimiter }));
        registry.RegisterReader(new DelimitedTextReader(DelimitedTextReader.TsvDescriptor, new DelimitedTextOptions { Delimiter = TsvDelimiter }));
        registry.RegisterWriter(new DelimitedTextWriter(DelimitedTextReader.CsvDescriptor, CsvDelimiter));
        registry.RegisterWriter(new DelimitedTextWriter(DelimitedTextReader.TsvDescriptor, TsvDelimiter));

        registry.RegisterReader(new TomlFormatReader());
        registry.RegisterWriter(new TomlFormatWriter());

        registry.RegisterReader(new IniFormatReader());
        registry.RegisterWriter(new IniFormatWriter());

        registry.RegisterReader(new PropertiesFormatReader());
        registry.RegisterWriter(new PropertiesFormatWriter());

        // Document Markup Languages
        registry.RegisterReader(new MarkdownFormatReader());
        registry.RegisterWriter(new MarkdownFormatWriter());

        registry.RegisterReader(new RtfFormatReader());
        registry.RegisterWriter(new RtfFormatWriter());

        registry.RegisterReader(new AsciiDocFormatReader());
        registry.RegisterWriter(new AsciiDocFormatWriter());

        registry.RegisterReader(new ReStructuredTextFormatReader());
        registry.RegisterWriter(new ReStructuredTextFormatWriter());

        registry.RegisterReader(new OrgFormatReader());
        registry.RegisterReader(new TextileFormatReader());
        registry.RegisterReader(new MediaWikiFormatReader());
        registry.RegisterReader(new BbCodeFormatReader());
        registry.RegisterReader(new LatexFormatReader());
        registry.RegisterReader(new TypstFormatReader());
        registry.RegisterReader(new MdxFormatReader());
        registry.RegisterReader(new SrtFormatReader());
        registry.RegisterReader(new WebVttFormatReader());

        // Packaged Documents & Books
        registry.RegisterReader(new OpenDocumentTextReader());
        registry.RegisterWriter(new OpenDocumentTextWriter());
        registry.RegisterReader(new OpenDocumentSpreadsheetReader());
        registry.RegisterWriter(new OpenDocumentSpreadsheetWriter());
        registry.RegisterReader(new OpenDocumentPresentationReader());
        registry.RegisterWriter(new OpenDocumentPresentationWriter());
        registry.RegisterReader(new OpenDocumentDrawingReader());
        registry.RegisterReader(new EpubReader());

        registry.RegisterReader(new OoxmlWordReader());
        registry.RegisterReader(new OoxmlSpreadsheetReader());
        registry.RegisterReader(new OoxmlPresentationReader());

        // PDF
        registry.RegisterReader(new PdfDocumentReader());

        return registry;
    }

    /// <summary>Creates a <see cref="DocumentConversionEngine"/> configured with all built-in formats.</summary>
    public static DocumentConversionEngine CreateDefaultEngine() => new(CreateDefaultRegistry());
}
