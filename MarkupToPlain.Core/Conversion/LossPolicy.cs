namespace MarkupToPlain.Core.Conversion;

/// <summary>Controls how conversions behave when known information loss is detected.</summary>
public enum LossPolicy
{
    /// <summary>Reject the conversion when information loss is detected.</summary>
    Fail = 0,

    /// <summary>Perform the conversion and emit diagnostic warnings.</summary>
    Warn = 1,

    /// <summary>Permit information loss without emitting loss warnings.</summary>
    Allow = 2
}
