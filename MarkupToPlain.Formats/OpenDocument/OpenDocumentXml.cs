using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;

namespace MarkupToPlain.Formats.OpenDocument;

/// <summary>The fixed XML of the OpenDocument files that are written: names, styles, and page layout.</summary>
internal static class OpenDocumentXml
{
    public static readonly XNamespace Style = "urn:oasis:names:tc:opendocument:xmlns:style:1.0";
    public static readonly XNamespace Fo = "urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0";

    private static readonly int[] HeadingSizes = [22, 18, 16, 14, 12, 12];

    public static XDocument Content(string bodyName, IEnumerable<XElement> body, IEnumerable<XElement>? styles = null) =>
        Root("document-content",
            new XElement(OpenDocumentMetadataHelper.OfficeNs + "automatic-styles", styles),
            new XElement(OpenDocumentMetadataHelper.OfficeNs + "body", new XElement(OpenDocumentMetadataHelper.OfficeNs + bodyName, body)));

    /// <summary>The styles that Writer and other programs show by name.</summary>
    public static XDocument TextStyles() =>
        Root("document-styles",
            new XElement(OpenDocumentMetadataHelper.OfficeNs + "styles",
                new XElement(Style + "default-style",
                    new XAttribute(Style + "family", "paragraph"),
                    TextProperties(("font-size", "11pt"), ("font-family", "Calibri, 'Liberation Sans', sans-serif"))),
                ParagraphStyle("Standard", "Standard", null, []),
                ParagraphStyle("Text_20_body", "Text body", "Standard", [("margin-bottom", "0.25cm")]),
                HeadingSizes.Select(static (size, index) => ParagraphStyle(
                    $"Heading_20_{Text(index + 1)}",
                    $"Heading {Text(index + 1)}",
                    "Standard",
                    [("margin-top", "0.45cm"), ("margin-bottom", "0.2cm"), ("keep-with-next", "always")],
                    ("font-size", $"{Text(size)}pt"),
                    ("font-weight", "bold"))),
                ParagraphStyle("Quotations", "Quotations", "Text_20_body", [("margin-left", "1cm"), ("margin-right", "1cm")]),
                ParagraphStyle("Preformatted_20_Text", "Preformatted Text", "Standard", [], ("font-family", "Consolas, 'Liberation Mono', monospace"), ("font-size", "10pt")),
                ParagraphStyle("Horizontal_20_Line", "Horizontal Line", "Standard", [("border-bottom", "0.5pt solid #808080"), ("margin-bottom", "0.5cm")]),
                ParagraphStyle("Table_20_Contents", "Table Contents", "Standard", []),
                ParagraphStyle("Table_20_Heading", "Table Heading", "Table_20_Contents", [], ("font-weight", "bold")),
                ParagraphStyle("Footnote", "Footnote", "Standard", [], ("font-size", "9pt")),
                TextStyle("Strong_20_Emphasis", "Strong Emphasis", ("font-weight", "bold")),
                TextStyle("Emphasis", "Emphasis", ("font-style", "italic")),
                TextStyle("Source_20_Text", "Source Text", ("font-family", "Consolas, 'Liberation Mono', monospace")),
                TextStyle("Internet_20_link", "Internet link", ("color", "#0563c1"))),
            new XElement(OpenDocumentMetadataHelper.OfficeNs + "automatic-styles", PageLayout("21cm", "29.7cm", "2cm")),
            MasterPages());

    /// <summary>A white widescreen page.</summary>
    public static XDocument SlideStyles() =>
        Root("document-styles",
            new XElement(OpenDocumentMetadataHelper.OfficeNs + "styles",
                new XElement(Style + "default-style",
                    new XAttribute(Style + "family", "graphic"),
                    TextProperties(("font-size", "18pt"), ("font-family", "Calibri, 'Liberation Sans', sans-serif"))),
                TextStyle("Strong_20_Emphasis", "Strong Emphasis", ("font-weight", "bold")),
                TextStyle("Emphasis", "Emphasis", ("font-style", "italic")),
                TextStyle("Source_20_Text", "Source Text", ("font-family", "Consolas, 'Liberation Mono', monospace")),
                TextStyle("Internet_20_link", "Internet link", ("color", "#0563c1"))),
            new XElement(OpenDocumentMetadataHelper.OfficeNs + "automatic-styles",
                PageLayout("28cm", "15.75cm", "0cm"),
                new XElement(Style + "style", new XAttribute(Style + "name", "dp1"), new XAttribute(Style + "family", "drawing-page"))),
            MasterPages(new XAttribute(OpenDocumentMetadataHelper.DrawNs + "style-name", "dp1")));

    public static IEnumerable<XElement> ContentStyles()
    {
        yield return ListStyle("L1", static level =>
            new XElement(OpenDocumentMetadataHelper.TextNs + "list-level-style-bullet",
                new XAttribute(OpenDocumentMetadataHelper.TextNs + "bullet-char", (level % 3) switch { 1 => "•", 2 => "◦", _ => "▪" })));
        yield return ListStyle("L2", static _ =>
            new XElement(OpenDocumentMetadataHelper.TextNs + "list-level-style-number",
                new XAttribute(Style + "num-format", "1"),
                new XAttribute(Style + "num-suffix", ".")));
        yield return new XElement(Style + "style",
            new XAttribute(Style + "name", "Celda"),
            new XAttribute(Style + "family", "table-cell"),
            new XElement(Style + "table-cell-properties", new XAttribute(Fo + "border", "0.5pt solid #808080"), new XAttribute(Fo + "padding", "0.1cm")));
        yield return new XElement(Style + "style",
            new XAttribute(Style + "name", "CeldaDiapositiva"),
            new XAttribute(Style + "family", "table-cell"),
            new XElement(Style + "graphic-properties", new XAttribute(OpenDocumentMetadataHelper.DrawNs + "fill", "none")),
            new XElement(Style + "paragraph-properties", new XAttribute(Fo + "border", "0.5pt solid #808080")));
        yield return AutomaticText("Volado", new XAttribute(Style + "text-position", "super 58%"));
        yield return AutomaticText("Negrita", new XAttribute(Fo + "font-weight", "bold"));
        yield return AutomaticText("Cursiva", new XAttribute(Fo + "font-style", "italic"));
        yield return AutomaticText("Codigo", new XAttribute(Fo + "font-family", "Consolas, 'Liberation Mono', monospace"));
        yield return new XElement(Style + "style",
            new XAttribute(Style + "name", "Titulo"),
            new XAttribute(Style + "family", "paragraph"),
            TextProperties(("font-size", "28pt"), ("font-weight", "bold")));
        foreach (var size in new[] { 18, 14, 11 })
        {
            yield return new XElement(Style + "style",
                new XAttribute(Style + "name", "Cuerpo" + Text(size)),
                new XAttribute(Style + "family", "paragraph"),
                new XElement(Style + "paragraph-properties", new XAttribute(Fo + "margin-bottom", "0.15cm")),
                TextProperties(("font-size", Text(size) + "pt")));
        }

        yield return new XElement(Style + "style",
            new XAttribute(Style + "name", "Caja"),
            new XAttribute(Style + "family", "graphic"),
            new XElement(Style + "graphic-properties",
                new XAttribute(OpenDocumentMetadataHelper.DrawNs + "stroke", "none"),
                new XAttribute(OpenDocumentMetadataHelper.DrawNs + "fill", "none"),
                new XAttribute(OpenDocumentMetadataHelper.DrawNs + "textarea-vertical-align", "top"),
                new XAttribute(OpenDocumentMetadataHelper.DrawNs + "auto-grow-height", "false")));
    }

    public static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);

    private static XDocument Root(string name, params object[] content) =>
        new(new XElement(OpenDocumentMetadataHelper.OfficeNs + name,
            new XAttribute(XNamespace.Xmlns + "office", OpenDocumentMetadataHelper.OfficeNs.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "text", OpenDocumentMetadataHelper.TextNs.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "table", OpenDocumentMetadataHelper.TableNs.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "draw", OpenDocumentMetadataHelper.DrawNs.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "presentation", OpenDocumentMetadataHelper.PresentationNs.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "svg", OpenDocumentMetadataHelper.SvgNs.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "xlink", OpenDocumentMetadataHelper.XlinkNs.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "style", Style.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "fo", Fo.NamespaceName),
            new XAttribute(OpenDocumentMetadataHelper.OfficeNs + "version", "1.4"),
            content));

    private static XElement ParagraphStyle(string name, string displayName, string? parent, (string Name, string Value)[] paragraph, params (string Name, string Value)[] text) =>
        new(Style + "style",
            new XAttribute(Style + "name", name),
            new XAttribute(Style + "display-name", displayName),
            new XAttribute(Style + "family", "paragraph"),
            parent is null ? null : new XAttribute(Style + "parent-style-name", parent),
            new XElement(Style + "paragraph-properties", paragraph.Select(static p => new XAttribute(Fo + p.Name, p.Value))),
            TextProperties(text));

    private static XElement TextStyle(string name, string displayName, params (string Name, string Value)[] text) =>
        new(Style + "style",
            new XAttribute(Style + "name", name),
            new XAttribute(Style + "display-name", displayName),
            new XAttribute(Style + "family", "text"),
            TextProperties(text));

    private static XElement AutomaticText(string name, XAttribute property) =>
        new(Style + "style", new XAttribute(Style + "name", name), new XAttribute(Style + "family", "text"), new XElement(Style + "text-properties", property));

    private static XElement TextProperties(params (string Name, string Value)[] properties) =>
        new(Style + "text-properties", properties.Select(static p => new XAttribute(Fo + p.Name, p.Value)));

    private static XElement PageLayout(string width, string height, string margin) =>
        new(Style + "page-layout",
            new XAttribute(Style + "name", "pm1"),
            new XElement(Style + "page-layout-properties",
                new XAttribute(Fo + "page-width", width),
                new XAttribute(Fo + "page-height", height),
                new XAttribute(Fo + "margin", margin)));

    private static XElement MasterPages(params object[] attributes) =>
        new(OpenDocumentMetadataHelper.OfficeNs + "master-styles",
            new XElement(Style + "master-page",
                new XAttribute(Style + "name", "Standard"),
                new XAttribute(Style + "page-layout-name", "pm1"),
                attributes));

    private static XElement ListStyle(string name, Func<int, XElement> create) =>
        new(OpenDocumentMetadataHelper.TextNs + "list-style",
            new XAttribute(Style + "name", name),
            Enumerable.Range(1, 10).Select(level =>
            {
                var element = create(level);
                element.Add(new XAttribute(OpenDocumentMetadataHelper.TextNs + "level", level));
                element.Add(new XElement(Style + "list-level-properties",
                    new XAttribute(OpenDocumentMetadataHelper.TextNs + "space-before", string.Create(CultureInfo.InvariantCulture, $"{(level - 1) * 0.6:0.##}cm")),
                    new XAttribute(OpenDocumentMetadataHelper.TextNs + "min-label-width", "0.6cm")),
                    TextProperties(("font-size", "100%")));
                return element;
            }));
}