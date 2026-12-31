using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Diagnostics;
using MarkupToPlain.Core.Formats;

namespace MarkupToPlain.CLI.Commands;

/// <summary>Converts one file, so that a file that cannot be opened is a failed result and the others continue.</summary>
internal static class FileConversion
{
    private const int BufferSize = 8192;

    /// <summary>Opens and converts a file.</summary>
    public static async Task<ConversionResult> RunAsync(
        DocumentConversionEngine engine,
        string path,
        FormatIdentifier? declared,
        FormatIdentifier target,
        ConversionOptions options,
        CancellationToken cancellationToken)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, BufferSize, useAsync: true);
            using var input = new FormatInput(stream, path, declaredFormat: declared, leaveOpen: true);
            var result = await engine.ConvertAsync(input, target, options, cancellationToken: cancellationToken).ConfigureAwait(false);
            return UnreadablePdf.Reject(result, options.LossPolicy);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return ConversionResult.Failure([new Diagnostic(DiagnosticCodes.ValidationFailed, DiagnosticSeverity.Error, ex.Message)], targetFormat: target);
        }
    }
}
