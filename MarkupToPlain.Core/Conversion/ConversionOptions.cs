using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using MarkupToPlain.Core.Resources;

namespace MarkupToPlain.Core.Conversion;

/// <summary>Configures limits, formatting, and loss behavior for document conversions.</summary>
public sealed class ConversionOptions
{
    private const int DefaultMaxInputBytes = 16 * 1024 * 1024;
    private const int DefaultMaxDepth = 128;
    private const int DefaultMaxNodes = 250_000;
    private const int DefaultIndentSize = 2;
    private const int MinIndentSize = 0;
    private const int MaxIndentSize = 16;
    private const int MinPositiveLimit = 1;
    private const int DefaultTimeoutSeconds = 30;

    /// <summary>Gets or sets the policy applied when information loss occurs.</summary>
    public LossPolicy LossPolicy { get; init; } = LossPolicy.Warn;

    /// <summary>Gets or sets the plain-text rendering profile name (<c>Readable</c>, <c>Accessible</c>, <c>Compact</c>, or <c>Verbatim</c>).</summary>
    public string TextProfile { get; init; } = nameof(ConversionProfile.Readable);

    /// <summary>Gets or sets whether link destination targets are included in plain-text output.</summary>
    public bool IncludeLinkTargets { get; init; } = true;

    /// <summary>Gets or sets whether image alternative text is included in plain-text output.</summary>
    public bool IncludeImageAlternatives { get; init; } = true;

    /// <summary>Gets or sets whether footnotes and endnotes are emitted.</summary>
    public bool IncludeFootnotes { get; init; } = true;

    /// <summary>Gets or sets whether document metadata headers are included when writing.</summary>
    public bool IncludeMetadata { get; init; }

    /// <summary>Gets or sets whether source comments are preserved where supported.</summary>
    public bool IncludeComments { get; init; }

    /// <summary>Gets or sets whether hidden content (such as hidden HTML elements or speaker notes) is included.</summary>
    public bool IncludeHiddenContent { get; init; }

    /// <summary>Gets or sets indentation width for structured output formats.</summary>
    public int IndentSize { get; init; } = DefaultIndentSize;

    /// <summary>Gets or sets the maximum permitted input size in bytes.</summary>
    public long MaxInputBytes { get; init; } = DefaultMaxInputBytes;

    /// <summary>Gets or sets the maximum permitted nesting depth.</summary>
    public int MaxDepth { get; init; } = DefaultMaxDepth;

    /// <summary>Gets or sets the maximum permitted node count in the intermediate document.</summary>
    public int MaxNodes { get; init; } = DefaultMaxNodes;

    /// <summary>Gets or sets the operation timeout.</summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(DefaultTimeoutSeconds);

    /// <summary>Gets or sets the fallback text encoding when no BOM or explicit charset is supplied.</summary>
    public Encoding DefaultEncoding { get; init; } = Encoding.UTF8;

    /// <summary>Gets or sets format-specific options keyed by option name.</summary>
    public IReadOnlyDictionary<string, string> FormatOptions { get; init; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Resolves <see cref="TextProfile"/> into a strongly typed <see cref="ConversionProfile"/>.</summary>
    public ConversionProfile ResolveProfile()
    {
        EnsureTextProfileProvided();
        return ParseProfile(TextProfile);
    }

    /// <summary>Validates option values and rejects contradictory or unsafe limits.</summary>
    public void Validate()
    {
        _ = ResolveProfile();

        if (IndentSize is < MinIndentSize or > MaxIndentSize)
        {
            throw new ArgumentOutOfRangeException(
                nameof(IndentSize),
                IndentSize,
                CoreStrings.Format(CoreStrings.IndentSizeOutOfRange, MinIndentSize, MaxIndentSize));
        }

        if (MaxInputBytes < MinPositiveLimit)
        {
            throw new ArgumentOutOfRangeException(nameof(MaxInputBytes), MaxInputBytes, CoreStrings.MaxInputBytesMustBePositive);
        }

        if (MaxDepth < MinPositiveLimit)
        {
            throw new ArgumentOutOfRangeException(nameof(MaxDepth), MaxDepth, CoreStrings.MaxDepthMustBePositive);
        }

        if (MaxNodes < MinPositiveLimit)
        {
            throw new ArgumentOutOfRangeException(nameof(MaxNodes), MaxNodes, CoreStrings.MaxNodesMustBePositive);
        }

        if (Timeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(Timeout), Timeout, CoreStrings.TimeoutMustBePositive);
        }

        ArgumentNullException.ThrowIfNull(DefaultEncoding);
        ArgumentNullException.ThrowIfNull(FormatOptions);
    }

    private void EnsureTextProfileProvided()
    {
        if (string.IsNullOrWhiteSpace(TextProfile))
        {
            throw new InvalidOperationException(CoreStrings.TextProfileNullOrWhitespace);
        }
    }

    private static ConversionProfile ParseProfile(string rawProfile)
    {
        var normalized = rawProfile.Trim().ToUpperInvariant();
        var matches = Enum.GetValues<ConversionProfile>()
            .Where(candidate => string.Equals(normalized, candidate.ToString().ToUpperInvariant(), StringComparison.Ordinal))
            .ToArray();

        return matches.Length == MinPositiveLimit
            ? matches[0]
            : throw new InvalidOperationException(CoreStrings.Format(CoreStrings.UnsupportedTextProfile, rawProfile));
    }
}
