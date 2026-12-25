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
using MarkupToPlain.Formats.Packages;

namespace MarkupToPlain.Formats.Ooxml;

/// <summary>A relationship of a package part, with its target already resolved.</summary>
internal sealed record OoxmlRelationship(string Target, string Type, bool IsExternal);

/// <summary>What the Word, Excel, and PowerPoint readers share: parts, relationships, metadata, and notices.</summary>
internal sealed class OoxmlPackage : IDisposable
{
    private readonly SafePackageReader _package;
    private readonly ConversionOptions _options;
    private readonly CancellationToken _cancellationToken;

    private OoxmlPackage(SafePackageReader package, ConversionOptions options, List<Diagnostic> diagnostics, CancellationToken cancellationToken)
    {
        _package = package;
        _options = options;
        _cancellationToken = cancellationToken;
        Diagnostics = diagnostics;
        ReportMacros();
    }

    public List<Diagnostic> Diagnostics { get; }

    public List<LossItem> Losses { get; } = [];

    public static async Task<(OoxmlPackage? Package, List<Diagnostic> Diagnostics)> OpenAsync(
        FormatInput input,
        ConversionOptions options,
        CancellationToken cancellationToken)
    {
        var (package, notices) = await SafePackageReader
            .OpenAsync(input.Stream, options.MaxInputBytes, cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        var diagnostics = new List<Diagnostic>(notices);
        return (package is null ? null : new OoxmlPackage(package, options, diagnostics, cancellationToken), diagnostics);
    }

    public void Dispose() => _package.Dispose();

    public async Task<XElement?> ReadAsync(string? path)
    {
        if (string.IsNullOrEmpty(path) || !_package.ContainsEntry(path))
        {
            return null;
        }

        var document = await _package.ReadEntryXmlAsync(path, _options, Diagnostics, _cancellationToken).ConfigureAwait(false);
        return document?.Root;
    }

    /// <summary>Reads the main part, which the package itself names, and reports when it is missing.</summary>
    public async Task<(XElement? Root, string Path)> ReadMainAsync(string usualPath, string formatName)
    {
        var relationships = await ReadRelationshipsAsync(string.Empty).ConfigureAwait(false);
        var path = relationships.Values.FirstOrDefault(static r => r.Type.EndsWith("/officeDocument", StringComparison.Ordinal))?.Target ?? usualPath;
        var root = await ReadAsync(path).ConfigureAwait(false) ?? await ReadAsync(usualPath).ConfigureAwait(false);
        if (root is null && Diagnostics.All(static d => d.Severity != DiagnosticSeverity.Error))
        {
            Diagnostics.Add(new Diagnostic(DiagnosticCodes.InvalidSyntax, DiagnosticSeverity.Error, $"{formatName} package is missing '{usualPath}'."));
        }

        return (root, path);
    }

    public async Task<Dictionary<string, OoxmlRelationship>> ReadRelationshipsAsync(string partPath)
    {
        var slash = partPath.LastIndexOf('/', StringComparison.Ordinal);
        var folder = slash < 0 ? string.Empty : partPath[..slash];
        var file = partPath[(slash + 1)..];
        var root = await ReadAsync(folder.Length == 0 ? $"_rels/{file}.rels" : $"{folder}/_rels/{file}.rels").ConfigureAwait(false);
        var map = new Dictionary<string, OoxmlRelationship>(StringComparer.Ordinal);
        foreach (var element in root?.Elements() ?? [])
        {
            if (element.Attribute("Id")?.Value is { Length: > 0 } id && element.Attribute("Target")?.Value is { Length: > 0 } target)
            {
                var isExternal = element.Attribute("TargetMode")?.Value == "External";
                map[id] = new OoxmlRelationship(isExternal ? target : Resolve(folder, target), element.Attribute("Type")?.Value ?? string.Empty, isExternal);
            }
        }

        return map;
    }

    public async Task<DocumentMetadata> ReadMetadataAsync(FormatIdentifier sourceFormat)
    {
        var core = await ReadAsync("docProps/core.xml").ConfigureAwait(false);
        return new DocumentMetadata(Value("title"), Value("creator"), Value("language"), Value("description"), sourceFormat);

        string? Value(string name) => core?.Elements().FirstOrDefault(e => e.Name.LocalName == name)?.Value is { Length: > 0 } value ? value : null;
    }

    private static string Resolve(string folder, string target)
    {
        if (target.StartsWith('/', StringComparison.Ordinal))
        {
            return target.TrimStart('/');
        }

        var parts = folder.Split('/', StringSplitOptions.RemoveEmptyEntries).ToList();
        foreach (var part in target.Split('/'))
        {
            if (part == "..")
            {
                if (parts.Count > 0)
                {
                    parts.RemoveAt(parts.Count - 1);
                }
            }
            else if (part is not ("." or ""))
            {
                parts.Add(part);
            }
        }

        return string.Join('/', parts);
    }

    private void ReportMacros()
    {
        if (!_package.Entries.Any(static e => e.NormalizedPath.EndsWith("vbaProject.bin", StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        Diagnostics.Add(new Diagnostic(
            DiagnosticCodes.ActiveContentIgnored,
            DiagnosticSeverity.Info,
            "Ignored embedded VBA macro project (vbaProject.bin); macros are never executed."));
        Losses.Add(new LossItem("Macros", "Embedded VBA macro binary is stripped.", 1));
    }
}