using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Diagnostics;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Formats;
using MarkupToPlain.Formats.Common;
using MarkupToPlain.Formats.Packages;

namespace MarkupToPlain.Formats.OpenDocument;

/// <summary>What the four OpenDocument readers need from a package, already loaded.</summary>
internal sealed record OpenDocumentPackage(
    XElement? Body,
    OpenDocumentParser Parser,
    DocumentMetadata Metadata,
    List<LossItem> Losses)
{
    /// <summary>Loads the package. The result has no package when it cannot be read, and the notices say why.</summary>
    public static async Task<(OpenDocumentPackage? Package, List<Diagnostic> Diagnostics)> LoadAsync(
        FormatInput input,
        FormatIdentifier format,
        string bodyName,
        ConversionOptions options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();

        var (opened, notices) = await SafePackageReader
            .OpenAsync(input.Stream, options.MaxInputBytes, cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        var diagnostics = new List<Diagnostic>(notices);
        if (opened is null)
        {
            return (null, diagnostics);
        }

        using var package = opened;
        if (await IsEncryptedAsync(package, options, cancellationToken).ConfigureAwait(false))
        {
            diagnostics.Add(new Diagnostic(DiagnosticCodes.InvalidSyntax, DiagnosticSeverity.Error, $"The {format.Value} file is protected with a password."));
            return (null, diagnostics);
        }

        var content = (await package.ReadEntryXmlAsync("content.xml", options, diagnostics, cancellationToken).ConfigureAwait(false))?.Root;
        if (content is null)
        {
            if (diagnostics.All(static d => d.Severity != DiagnosticSeverity.Error))
            {
                diagnostics.Add(new Diagnostic(DiagnosticCodes.InvalidSyntax, DiagnosticSeverity.Error, $"{format.Value} package is missing 'content.xml'."));
            }

            return (null, diagnostics);
        }

        var losses = new List<LossItem>();
        ReportMacros(package, diagnostics, losses);
        var styles = (await package.ReadEntryXmlAsync("styles.xml", options, diagnostics, cancellationToken).ConfigureAwait(false))?.Root;
        var formulas = await ReadFormulasAsync(package, content, options, cancellationToken).ConfigureAwait(false);
        var metadata = await OpenDocumentMetadataHelper.ReadMetadataAsync(package, format, options, diagnostics, cancellationToken).ConfigureAwait(false);
        var body = content.Element(OpenDocumentMetadataHelper.OfficeNs + "body")?.Element(OpenDocumentMetadataHelper.OfficeNs + bodyName);
        var parser = new OpenDocumentParser(options, new OpenDocumentStyles(styles, content), formulas);
        return (new OpenDocumentPackage(body, parser, metadata, losses), diagnostics);
    }

    private static async Task<bool> IsEncryptedAsync(SafePackageReader package, ConversionOptions options, CancellationToken cancellationToken)
    {
        var manifest = await package.ReadEntryXmlAsync("META-INF/manifest.xml", options, new List<Diagnostic>(), cancellationToken).ConfigureAwait(false);
        return manifest?.Root?.Descendants().Any(static e => e.Name.LocalName == "encryption-data") == true;
    }

    private static void ReportMacros(SafePackageReader package, List<Diagnostic> diagnostics, List<LossItem> losses)
    {
        var count = package.Entries
            .Count(static e => e.NormalizedPath.StartsWith("Basic/", StringComparison.OrdinalIgnoreCase) ||
                               e.NormalizedPath.StartsWith("Scripts/", StringComparison.OrdinalIgnoreCase));
        if (count == 0)
        {
            return;
        }

        diagnostics.Add(new Diagnostic(
            DiagnosticCodes.ActiveContentIgnored,
            DiagnosticSeverity.Info,
            $"Ignored {count} script/macro archive entry(ies); macros are never executed."));
        losses.Add(new LossItem("Macros", "Embedded ODF Basic/Scripts entries are never executed.", count));
    }

    /// <summary>Formulas are small documents inside the package that the text points to.</summary>
    private static async Task<Dictionary<string, string>> ReadFormulasAsync(
        SafePackageReader package,
        XElement content,
        ConversionOptions options,
        CancellationToken cancellationToken)
    {
        var formulas = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var target in content.Descendants(OpenDocumentMetadataHelper.DrawNs + "object")
            .Select(static o => o.Attribute(OpenDocumentMetadataHelper.XlinkNs + "href")?.Value).OfType<string>().Distinct(StringComparer.Ordinal))
        {
            var folder = target.StartsWith("./", StringComparison.Ordinal) ? target[2..] : target;
            var path = folder.TrimEnd('/') + "/content.xml";
            if (folder.Contains("..", StringComparison.Ordinal) || !package.ContainsEntry(path))
            {
                continue;
            }

            var root = (await package.ReadEntryXmlAsync(path, options, new List<Diagnostic>(), cancellationToken).ConfigureAwait(false))?.Root;
            if (root?.Name.LocalName == "math")
            {
                formulas[target] = MathMlText.Read(root);
            }
        }

        return formulas;
    }
}