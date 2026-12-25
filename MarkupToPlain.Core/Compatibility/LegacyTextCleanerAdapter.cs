using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Formats;

namespace MarkupToPlain.Core.Compatibility;

/// <summary>Adapts the legacy synchronous <see cref="ITextCleaner"/> contract to <see cref="DocumentConversionEngine"/>.</summary>
public sealed class LegacyTextCleanerAdapter : ITextCleaner
{
    private const string PlainTextFormatName = "TXT";
    private const string InputFilePrefix = "input";

    private readonly DocumentConversionEngine _engine;
    private readonly ITextCleaner _fallback;
    private readonly ConversionOptions _options;

    /// <summary>Initializes a new <see cref="LegacyTextCleanerAdapter"/>.</summary>
    public LegacyTextCleanerAdapter(
        DocumentConversionEngine engine,
        ITextCleaner? fallback = null,
        ConversionOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(engine);
        _engine = engine;
        _fallback = fallback ?? new MarkupTextCleaner();
        _options = options ?? new ConversionOptions { LossPolicy = LossPolicy.Allow };
    }

    /// <inheritdoc />
    public string Clean(string content, string extension)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(extension);

        var matches = _engine.Registry.FindByExtension(extension);
        if (matches.Count == 0)
        {
            return _fallback.Clean(content, extension);
        }

        var sourceFormat = matches[0].Id;
        var targetFormat = new FormatIdentifier(PlainTextFormatName);
        if (_engine.Registry.GetReader(sourceFormat) is null ||
            _engine.Registry.GetWriter(targetFormat) is null)
        {
            return _fallback.Clean(content, extension);
        }

        var result = Task.Run(() => ConvertAsyncCore(content, extension, sourceFormat, targetFormat))
            .GetAwaiter()
            .GetResult();

        return result.Succeeded && result.Content is not null
            ? result.Content
            : _fallback.Clean(content, extension);
    }

    private async Task<ConversionResult> ConvertAsyncCore(
        string content,
        string extension,
        FormatIdentifier sourceFormat,
        FormatIdentifier targetFormat)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(content));
        using var input = new FormatInput(
            stream,
            fileName: string.Concat(InputFilePrefix, extension),
            declaredFormat: sourceFormat,
            encoding: Encoding.UTF8,
            leaveOpen: true);

        return await _engine.ConvertAsync(input, targetFormat, _options).ConfigureAwait(false);
    }
}
