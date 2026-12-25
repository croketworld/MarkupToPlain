namespace MarkupToPlain.Core.Diagnostics;

/// <summary>Defines stable diagnostic codes produced by MarkupToPlain.</summary>
public static class DiagnosticCodes
{
    /// <summary>The input format could not be determined.</summary>
    public const string FormatUnknown = "MTP0001";

    /// <summary>Multiple candidate formats matched or declaration conflicted with content.</summary>
    public const string FormatAmbiguous = "MTP0002";

    /// <summary>No reader or writer supports the requested conversion path.</summary>
    public const string UnsupportedConversionPath = "MTP0003";

    /// <summary>Input exceeded configured byte limits.</summary>
    public const string InputTooLarge = "MTP0004";

    /// <summary>Document structure exceeded configured nesting depth.</summary>
    public const string DepthLimitExceeded = "MTP0005";

    /// <summary>Document exceeded configured maximum node count.</summary>
    public const string NodeLimitExceeded = "MTP0006";

    /// <summary>Operation exceeded configured timeout or was cancelled.</summary>
    public const string OperationCancelledOrTimedOut = "MTP0007";

    /// <summary>Input content is malformed or failed parsing.</summary>
    public const string InvalidSyntax = "MTP0008";

    /// <summary>Known semantic or structural loss occurred during conversion.</summary>
    public const string InformationLossDetected = "MTP0009";

    /// <summary>Conversion was rejected because loss policy is set to Fail.</summary>
    public const string InformationLossRejected = "MTP0010";

    /// <summary>Document validation reported one or more issues.</summary>
    public const string ValidationFailed = "MTP0011";

    /// <summary>A DTD or external entity reference was blocked for security.</summary>
    public const string DtdBlocked = "MTP0012";

    /// <summary>Active content such as scripts or macros was stripped or ignored.</summary>
    public const string ActiveContentIgnored = "MTP0013";

    /// <summary>An archive entry failed safety checks (Zip Slip, ratio, or count limits).</summary>
    public const string UnsafeArchiveEntry = "MTP0014";

    /// <summary>A transformation profile rule was invalid or rejected.</summary>
    public const string TransformationError = "MTP0015";
}
