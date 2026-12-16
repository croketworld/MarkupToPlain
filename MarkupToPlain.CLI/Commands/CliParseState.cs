using System;
using System.Collections.Generic;
using System.Text;
using MarkupToPlain.Core.Conversion;

namespace MarkupToPlain.CLI.Commands;

internal sealed class CliParseState
{
    public string Command { get; set; } = string.Empty;
    public bool IsLegacy { get; set; }
    public List<string> SubArgs { get; } = [];
    public List<string> Inputs { get; } = [];
    public List<string> Includes { get; } = [];
    public List<string> Excludes { get; } = [];
    public Dictionary<string, string> FormatOptions { get; } = new(StringComparer.OrdinalIgnoreCase);
    public string? From { get; set; }
    public string? To { get; set; }
    public string? Output { get; set; }
    public string Profile { get; set; } = nameof(ConversionProfile.Readable);
    public LossPolicy LossPolicy { get; set; } = LossPolicy.Warn;
    public Encoding Encoding { get; set; } = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
    public string? Language { get; set; }
    public bool Overwrite { get; set; }
    public bool DryRun { get; set; }
    public bool Json { get; set; }
    public bool Silent { get; set; }
    public bool ShowHelp { get; set; }

    public CliOptions Build() =>
        new()
        {
            Command = Command,
            SubCommandArgs = SubArgs,
            Inputs = Inputs,
            FromFormat = From,
            ToFormat = To,
            Output = Output,
            TextProfile = Profile,
            LossPolicy = LossPolicy,
            Encoding = Encoding,
            Language = Language,
            FormatOptions = FormatOptions,
            Includes = Includes,
            Excludes = Excludes,
            Overwrite = Overwrite,
            DryRun = DryRun,
            Json = Json,
            Silent = Silent,
            ShowHelp = ShowHelp,
            IsLegacyInvocation = IsLegacy
        };
}
