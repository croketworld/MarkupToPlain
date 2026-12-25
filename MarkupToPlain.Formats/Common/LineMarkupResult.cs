using System.Collections.Generic;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Diagnostics;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Formats;

namespace MarkupToPlain.Formats.Common;

/// <summary>Builds the result of a text markup reader, with the notices of what it left out.</summary>
internal static class LineMarkupResult
{
    public static FormatReadResult Create(
        List<BlockNode> blocks,
        LineMarkupContext context,
        FormatIdentifier format,
        string externalFeature,
        string externalReason)
    {
        var diagnostics = new List<Diagnostic>();
        var losses = new List<LossItem>();
        if (context.IgnoredExternalContent > 0)
        {
            diagnostics.Add(new Diagnostic(DiagnosticCodes.ActiveContentIgnored, DiagnosticSeverity.Info, externalReason));
            losses.Add(new LossItem(externalFeature, externalReason, context.IgnoredExternalContent));
        }

        if (context.UnknownCommands > 0)
        {
            losses.Add(new LossItem("UnknownCommands", "Commands or templates that are not supported were left out; their text was kept when possible.", context.UnknownCommands));
        }

        var metadata = new DocumentMetadata(context.Title, context.Author, context.Language, sourceFormat: format, customProperties: context.Properties);
        return new FormatReadResult(new Document(blocks, metadata, context.BuildFootnotes()), diagnostics, losses);
    }
}