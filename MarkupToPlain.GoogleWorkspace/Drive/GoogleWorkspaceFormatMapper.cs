using System;
using System.Collections.Generic;
using System.Linq;
using MarkupToPlain.Core.Formats;

namespace MarkupToPlain.GoogleWorkspace.Drive;

/// <summary>Maps Google Workspace MIME types to compatible local MarkupToPlain export formats.</summary>
public static class GoogleWorkspaceFormatMapper
{
    /// <summary>Google Docs MIME type.</summary>
    public const string GoogleDocsMime = "application/vnd.google-apps.document";

    /// <summary>Google Sheets MIME type.</summary>
    public const string GoogleSheetsMime = "application/vnd.google-apps.spreadsheet";

    /// <summary>Google Slides MIME type.</summary>
    public const string GoogleSlidesMime = "application/vnd.google-apps.presentation";

    /// <summary>Google Drawings MIME type.</summary>
    public const string GoogleDrawingsMime = "application/vnd.google-apps.drawing";

    private static readonly Dictionary<string, (string Mime, FormatIdentifier FormatId)[]> PreferredExports =
        new(StringComparer.OrdinalIgnoreCase)
        {
            [GoogleDocsMime] =
            [
                ("application/vnd.oasis.opendocument.text", new FormatIdentifier("odt")),
                ("application/vnd.openxmlformats-officedocument.wordprocessingml.document", new FormatIdentifier("docx")),
                ("text/html", new FormatIdentifier("html")),
                ("text/plain", new FormatIdentifier("txt")),
                ("application/pdf", new FormatIdentifier("pdf"))
            ],
            [GoogleSheetsMime] =
            [
                ("application/vnd.oasis.opendocument.spreadsheet", new FormatIdentifier("ods")),
                ("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", new FormatIdentifier("xlsx")),
                ("text/csv", new FormatIdentifier("csv")),
                ("application/pdf", new FormatIdentifier("pdf"))
            ],
            [GoogleSlidesMime] =
            [
                ("application/vnd.oasis.opendocument.presentation", new FormatIdentifier("odp")),
                ("application/vnd.openxmlformats-officedocument.presentationml.presentation", new FormatIdentifier("pptx")),
                ("text/plain", new FormatIdentifier("txt")),
                ("application/pdf", new FormatIdentifier("pdf"))
            ],
            [GoogleDrawingsMime] =
            [
                ("image/svg+xml", new FormatIdentifier("svg")),
                ("application/pdf", new FormatIdentifier("pdf"))
            ]
        };

    /// <summary>Selects the highest-fidelity local export MIME and <see cref="FormatIdentifier"/> supported by both Drive and <paramref name="registry"/>.</summary>
    public static (string ExportMimeType, FormatIdentifier LocalFormatId) ResolveExportTarget(
        string sourceMimeType,
        FormatRegistry registry,
        GoogleExportFormats? serverSupportedFormats = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceMimeType);
        ArgumentNullException.ThrowIfNull(registry);

        if (!PreferredExports.TryGetValue(sourceMimeType, out var candidates))
        {
            throw new NotSupportedException($"Unsupported Google Workspace MIME type '{sourceMimeType}'.");
        }

        var match = candidates
            .Cast<(string Mime, FormatIdentifier FormatId)?>()
            .FirstOrDefault(c => IsCandidateAcceptable(sourceMimeType, c!.Value, registry, serverSupportedFormats));

        return match ?? candidates[0];
    }

    private static bool IsCandidateAcceptable(
        string sourceMimeType,
        (string Mime, FormatIdentifier FormatId) candidate,
        FormatRegistry registry,
        GoogleExportFormats? serverSupportedFormats)
    {
        if (registry.GetReader(candidate.FormatId) is null)
        {
            return false;
        }

        if (serverSupportedFormats is null || serverSupportedFormats.FormatsBySourceMime.Count == 0)
        {
            return true;
        }

        return serverSupportedFormats.IsExportSupported(sourceMimeType, candidate.Mime);
    }
}
