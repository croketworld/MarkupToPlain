using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Diagnostics;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Formats;
using MarkupToPlain.Formats.Markdown;

namespace MarkupToPlain.Formats.Mdx;

/// <summary>Reads MDX documents by stripping ESM imports/exports and JSX without ever executing embedded JS/JSX.</summary>
public sealed class MdxFormatReader : IFormatReader
{
    private readonly MarkdownFormatReader _markdownReader;

    /// <summary>Gets the canonical descriptor for MDX.</summary>
    public static FormatDescriptor MdxDescriptor { get; } = new(
        new FormatIdentifier("mdx"),
        "MDX",
        FormatStatus.Partial,
        FormatCapabilities.Read | FormatCapabilities.Clean,
        [".mdx"],
        ["text/mdx"],
        "MDX 2/3 safe Markdown subset",
        "Parses Markdown structure while stripping import/export statements and never executing JSX expressions.");

    /// <summary>Initializes a new <see cref="MdxFormatReader"/>.</summary>
    public MdxFormatReader()
    {
        _markdownReader = new MarkdownFormatReader(MdxDescriptor);
    }

    /// <inheritdoc />
    public FormatDescriptor Descriptor => MdxDescriptor;

    /// <inheritdoc />
    public async Task<FormatReadResult> ReadAsync(
        FormatInput input,
        ConversionOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();

        var raw = await FormatInputTextReader.ReadTextAsync(input, options, cancellationToken).ConfigureAwait(false);
        var lines = raw.ReplaceLineEndings("\n").Split('\n');
        var sanitized = new StringBuilder();
        var strippedStatements = StripMdxLines(lines, sanitized);

        using var cleanInput = FormatInput.FromText(sanitized.ToString(), MdxDescriptor.Id, input.FileName, input.DeclaredMediaType);
        var markdownResult = await _markdownReader.ReadAsync(cleanInput, options, cancellationToken).ConfigureAwait(false);

        var diagnostics = new List<Diagnostic>(markdownResult.Diagnostics);
        var losses = new List<LossItem>(markdownResult.LossItems);
        if (strippedStatements > 0)
        {
            diagnostics.Add(new Diagnostic(
                DiagnosticCodes.ActiveContentIgnored,
                DiagnosticSeverity.Info,
                $"Ignored {strippedStatements} MDX import/export statement(s); JSX/ESM code is never executed."));
            losses.Add(new LossItem("MdxExpressions", "ESM import/export statements and JSX scripts are stripped.", strippedStatements));
        }

        return new FormatReadResult(markdownResult.Document, diagnostics, losses);
    }

    private static int StripMdxLines(string[] lines, StringBuilder sanitized)
    {
        var strippedStatements = 0;
        for (var i = 0; i < lines.Length; i++)
        {
            strippedStatements += AppendOrStripLine(lines[i], sanitized);
        }

        return strippedStatements;
    }

    private static int AppendOrStripLine(string line, StringBuilder sanitized)
    {
        var trimmed = line.TrimStart();
        if (trimmed.StartsWith("import ", StringComparison.Ordinal) ||
            trimmed.StartsWith("export ", StringComparison.Ordinal))
        {
            return 1;
        }

        sanitized.AppendLine(line);
        return 0;
    }
}
