using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;
using MarkupToPlain.Core.Formats;

namespace MarkupToPlain.Core.Tests.Conversion;

internal sealed class StubReader : IFormatReader
{
    public FormatDescriptor Descriptor { get; } = new(
        new FormatIdentifier("stub"),
        "Stub",
        FormatStatus.Experimental,
        FormatCapabilities.Read,
        [".stub"],
        ["text/x-stub"]);

    public Task<FormatReadResult> ReadAsync(
        FormatInput input,
        ConversionOptions options,
        CancellationToken cancellationToken = default)
    {
        var doc = new Document(
        [
            new ParagraphNode([new StrongNode([new TextRunNode("Hello world")])])
        ]);
        return Task.FromResult(new FormatReadResult(doc));
    }
}
