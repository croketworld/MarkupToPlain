using System;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;
using MarkupToPlain.Core.Text;
using Xunit;

namespace MarkupToPlain.Core.Tests.Text;

/// <summary>Unit tests for the intermediate document model and plain-text writer profiles.</summary>
public sealed class DocumentModelAndPlainTextWriterTests
{
    /// <summary>Verifies node counting, depth computation, and limit enforcement.</summary>
    [Fact]
    public static void DocumentComputesDepthAndEnforcesLimits()
    {
        var doc = new Document(
        [
            new BlockQuoteNode(
            [
                new ParagraphNode([new TextRunNode("Nested text")])
            ])
        ]);

        Assert.Equal(3, doc.ComputeMaxDepth());
        Assert.Equal(3, doc.CountTotalNodes());

        var issues = doc.ValidateLimits(new ConversionOptions { MaxDepth = 2, MaxNodes = 2 });
        Assert.Equal(2, issues.Count);
    }

    /// <summary>Verifies readable, accessible, and compact profiles produce deterministic plain text.</summary>
    [Fact]
    public static void PlainTextWriterRendersProfilesDeterministically()
    {
        var doc = new Document(
        [
            new HeadingNode(1, [new TextRunNode("Release Notes")]),
            new ParagraphNode(
            [
                new TextRunNode("Visit "),
                new LinkNode("https://example.com", [new StrongNode([new TextRunNode("Docs")])]),
                new TextRunNode(" "),
                new ImageNode("logo.png", "Logo")
            ]),
            new ListNode(true,
            [
                new ListItemNode([new ParagraphNode([new TextRunNode("First")])], isChecked: true)
            ])
        ]);

        var readable = PlainTextWriter.Render(doc, new PlainTextWriterOptions { Profile = PlainTextProfile.Readable });
        Assert.Contains("Release Notes", readable, StringComparison.Ordinal);
        Assert.Contains("Docs (https://example.com)", readable, StringComparison.Ordinal);
        Assert.Contains("1. [x] First", readable, StringComparison.Ordinal);

        var accessible = PlainTextWriter.Render(doc, new PlainTextWriterOptions { Profile = PlainTextProfile.Accessible });
        Assert.Contains("[H1] Release Notes", accessible, StringComparison.Ordinal);
        Assert.Contains("[Image: Logo]", accessible, StringComparison.Ordinal);

        var compact = PlainTextWriter.Render(doc, new PlainTextWriterOptions { Profile = PlainTextProfile.Compact });
        Assert.DoesNotContain(Environment.NewLine + Environment.NewLine, compact, StringComparison.Ordinal);
    }
}
