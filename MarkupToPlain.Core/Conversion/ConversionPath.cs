namespace MarkupToPlain.Core.Conversion;

/// <summary>Identifies the execution strategy selected for a conversion.</summary>
public enum ConversionPath
{
    /// <summary>Source format is parsed into the intermediate document model and written to the target format.</summary>
    ViaIntermediateDocument = 0
}
