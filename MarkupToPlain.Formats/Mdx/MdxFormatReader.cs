using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Diagnostics;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Formats;
using MarkupToPlain.Formats.Markdown;

namespace MarkupToPlain.Formats.Mdx;

/// <summary>Reads MDX documents by stripping ESM imports/exports and JSX without ever executing embedded JS/JSX.</summary>
public sealed partial class MdxFormatReader : IFormatReader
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

    /// <summary>Drops statements (which can span lines until a blank one) and comments, but leaves code samples alone.</summary>
    private static int StripMdxLines(string[] lines, StringBuilder sanitized)
    {
        var strippedStatements = 0;
        var fence = string.Empty;
        var inStatement = false;
        foreach (var line in lines)
        {
            var trimmed = line.TrimStart();
            if (fence.Length > 0)
            {
                fence = trimmed.StartsWith(fence, StringComparison.Ordinal) ? string.Empty : fence;
            }
            else if (trimmed.StartsWith("```", StringComparison.Ordinal) || trimmed.StartsWith("~~~", StringComparison.Ordinal))
            {
                fence = trimmed[..3];
            }
            else if (line.StartsWith("import ", StringComparison.Ordinal) || line.StartsWith("export ", StringComparison.Ordinal))
            {
                strippedStatements++;
                inStatement = true;
                continue;
            }
            else if (inStatement && trimmed.Length > 0)
            {
                continue;
            }

            inStatement = false;
            sanitized.AppendLine(fence.Length > 0 ? line : CommentPattern().Replace(line, string.Empty));
        }

        return strippedStatements;
    }

    [GeneratedRegex(@"\{/\*.*?\*/\}")]
    private static partial Regex CommentPattern();
}
