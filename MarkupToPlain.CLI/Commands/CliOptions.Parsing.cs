using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using MarkupToPlain.Formats.DelimitedText;

namespace MarkupToPlain.CLI.Commands;

internal sealed partial class CliOptions
{
    private static bool TryParseCore(string[] args, string? language, out CliOptions parsed, out string? errorMessage)
    {
        errorMessage = null;
        var state = new CliParseState { Language = language };
        var index = ResolveInitialCommand(args, state);

        var keepParsing = true;
        while (index < args.Length && keepParsing)
        {
            keepParsing = TryProcessToken(args, ref index, state, out errorMessage);
        }

        if (!keepParsing)
        {
            parsed = new CliOptions();
            return false;
        }

        parsed = state.Build();
        return true;
    }

    private static bool TryExtractLanguageOverride(string[] args, out string? cultureName, out string? errorMessage)
    {
        cultureName = null;
        errorMessage = null;

        var index = InitialArgIndex;
        while (index < args.Length && TryScanLanguageOption(args, ref index, ref cultureName, out errorMessage))
        {
        }

        return errorMessage is null;
    }

    private static bool TryScanLanguageOption(
        string[] args,
        ref int index,
        ref string? cultureName,
        out string? errorMessage)
    {
        errorMessage = null;
        if (!IsLanguageOption(args[index]))
        {
            index += FlagIndexIncrement;
            return true;
        }

        if (!TryReadLanguageOptionAt(args, index, out cultureName, out errorMessage))
        {
            return false;
        }

        index += OptionPairIncrement;
        return true;
    }

    private static bool IsLanguageOption(string token) =>
        string.Equals(token, OptionLanguage, StringComparison.Ordinal) ||
        string.Equals(token, OptionLanguageLong, StringComparison.Ordinal);

    private static bool TryReadLanguageOptionAt(string[] args, int index, out string? cultureName, out string? errorMessage)
    {
        cultureName = null;
        errorMessage = null;

        if (index + FlagIndexIncrement >= args.Length)
        {
            errorMessage = UiText.Format(UiText.MissingOptionValueError, args[index]);
            return false;
        }

        var candidate = args[index + FlagIndexIncrement];
        if (!TryNormalizeLanguage(candidate, out cultureName))
        {
            errorMessage = UiText.Format(UiText.UnsupportedLanguageError, candidate);
            return false;
        }

        return true;
    }

    private static int ResolveInitialCommand(string[] args, CliParseState state)
    {
        if (args.Length == InitialArgIndex || args[InitialArgIndex].StartsWith(OptionPrefixChar, StringComparison.Ordinal))
        {
            state.Command = CommandClean;
            state.IsLegacy = true;
            return InitialArgIndex;
        }

        var candidate = args[InitialArgIndex].ToUpperInvariant();
        if (IsKnownCommand(candidate))
        {
            state.Command = candidate;
            return FlagIndexIncrement;
        }

        state.Command = CommandClean;
        state.IsLegacy = true;
        return InitialArgIndex;
    }

    private static bool IsKnownCommand(string candidate) =>
        candidate is CommandConvert or CommandClean or CommandInspect or CommandValidate or CommandFormats or CommandBatch;

    private static bool TryProcessToken(string[] args, ref int index, CliParseState state, out string? errorMessage)
    {
        errorMessage = null;
        var token = args[index];

        if (TryHandleFlag(token, ref index, state))
        {
            return true;
        }

        if (IsValueOption(token))
        {
            return TryHandleValueOption(args, ref index, token, state, out errorMessage);
        }

        return TryHandlePositionalOrSubOption(args, ref index, token, state, out errorMessage);
    }

    private static bool TryHandleFlag(string token, ref int index, CliParseState state)
    {
        if (token is OptionHelp or OptionHelpShort)
        {
            state.ShowHelp = true;
            index += FlagIndexIncrement;
            return true;
        }

        if (string.Equals(token, OptionSilent, StringComparison.Ordinal))
        {
            state.Silent = true;
            index += FlagIndexIncrement;
            return true;
        }

        if (string.Equals(token, OptionJson, StringComparison.Ordinal))
        {
            state.Json = true;
            index += FlagIndexIncrement;
            return true;
        }

        if (string.Equals(token, OptionDryRun, StringComparison.Ordinal))
        {
            state.DryRun = true;
            index += FlagIndexIncrement;
            return true;
        }

        if (string.Equals(token, OptionOverwrite, StringComparison.Ordinal))
        {
            state.Overwrite = true;
            index += FlagIndexIncrement;
            return true;
        }

        return false;
    }

    private static bool IsValueOption(string token) =>
        token is OptionFrom or OptionTo or OptionOutput or OptionOutputShort or OptionProfile or OptionLossPolicy or OptionEncoding or OptionLanguage or OptionLanguageLong or OptionInclude or OptionExclude or OptionFormatOptions;

    private static bool TryHandleValueOption(
        string[] args,
        ref int index,
        string token,
        CliParseState state,
        out string? errorMessage)
    {
        if (!TryConsumeValue(args, ref index, token, out var value, out errorMessage))
        {
            return false;
        }

        return ApplyValueOption(token, value!, state, out errorMessage);
    }

    private static bool ApplyValueOption(string token, string value, CliParseState state, out string? errorMessage)
    {
        errorMessage = null;
        if (string.Equals(token, OptionFrom, StringComparison.Ordinal))
        {
            state.From = value;
            return true;
        }

        if (string.Equals(token, OptionTo, StringComparison.Ordinal))
        {
            state.To = value;
            return true;
        }

        if (token is OptionOutput or OptionOutputShort)
        {
            state.Output = value;
            return true;
        }

        if (string.Equals(token, OptionProfile, StringComparison.Ordinal))
        {
            state.Profile = value;
            return true;
        }

        if (string.Equals(token, OptionInclude, StringComparison.Ordinal))
        {
            state.Includes.Add(value);
            return true;
        }

        if (string.Equals(token, OptionExclude, StringComparison.Ordinal))
        {
            state.Excludes.Add(value);
            return true;
        }

        if (string.Equals(token, OptionFormatOptions, StringComparison.Ordinal))
        {
            return ParseFormatOptionPairs(value, state.FormatOptions, out errorMessage);
        }

        if (IsLanguageOption(token))
        {
            return ApplyLanguageOption(value, state, out errorMessage);
        }

        return ApplyValidatedValueOption(token, value, state, out errorMessage);
    }

    private static bool ApplyLanguageOption(string value, CliParseState state, out string? errorMessage)
    {
        errorMessage = null;
        if (TryNormalizeLanguage(value, out var normalized))
        {
            state.Language = normalized;
            return true;
        }

        errorMessage = UiText.Format(UiText.UnsupportedLanguageError, value);
        return false;
    }

    private static bool ApplyValidatedValueOption(string token, string value, CliParseState state, out string? errorMessage) =>
        string.Equals(token, OptionLossPolicy, StringComparison.Ordinal)
            ? ApplyLossPolicyOption(value, state, out errorMessage)
            : ApplyEncodingOption(value, state, out errorMessage);

    private static bool ApplyLossPolicyOption(string value, CliParseState state, out string? errorMessage)
    {
        errorMessage = null;
        if (TryParseLossPolicy(value, out var policy))
        {
            state.LossPolicy = policy;
            return true;
        }

        errorMessage = UiText.Format(UiText.InvalidLossPolicyError, value);
        return false;
    }

    private static bool ApplyEncodingOption(string value, CliParseState state, out string? errorMessage)
    {
        errorMessage = null;
        if (TryGetEncoding(value, out var enc))
        {
            state.Encoding = enc;
            return true;
        }

        errorMessage = UiText.Format(UiText.UnsupportedEncodingError, value);
        return false;
    }

    private static bool TryHandlePositionalOrSubOption(
        string[] args,
        ref int index,
        string token,
        CliParseState state,
        out string? errorMessage)
    {
        errorMessage = null;
        if (string.Equals(token, StandardInputToken, StringComparison.Ordinal))
        {
            state.Inputs.Add(token);
            index += FlagIndexIncrement;
            return true;
        }

        if (token.StartsWith(OptionPrefixChar, StringComparison.Ordinal))
        {
            return TryHandleSubCommandOption(args, ref index, token, state, out errorMessage);
        }

        AddPositionalArgument(token, state);
        index += FlagIndexIncrement;
        return true;
    }

    private static bool TryHandleSubCommandOption(
        string[] args,
        ref int index,
        string token,
        CliParseState state,
        out string? errorMessage)
    {
        errorMessage = string.Concat(UiText.UnknownCommandError, token);
        return false;
    }

    private static void AddPositionalArgument(string token, CliParseState state)
    {
        state.Inputs.Add(token);
    }

    private static bool TryConsumeValue(string[] args, ref int index, string optionName, out string? value, out string? error)
    {
        if (index + FlagIndexIncrement >= args.Length)
        {
            value = null;
            error = UiText.Format(UiText.MissingOptionValueError, optionName);
            return false;
        }

        value = args[index + FlagIndexIncrement];
        index += OptionPairIncrement;
        error = null;
        return true;
    }

    private static bool TryGetEncoding(string name, out Encoding encoding)
    {
        try
        {
            encoding = Encoding.GetEncoding(name);
            return true;
        }
        catch (ArgumentException)
        {
            encoding = Encoding.UTF8;
            return false;
        }
    }

    private static bool ParseFormatOptionPairs(string raw, Dictionary<string, string> target, out string? errorMessage)
    {
        foreach (var pair in FormatOptionPairs().Split(raw).Where(static p => p.Length > 0))
        {
            var eq = pair.IndexOf(KeyValueSeparatorChar, StringComparison.Ordinal);
            var name = eq < 0 ? pair.Trim() : pair[..eq].Trim();
            var value = eq < 0 ? string.Empty : pair[(eq + 1)..].Trim(' ');
            var isValid = name.ToUpperInvariant() switch
            {
                "SHEET" => value.Length > 0,
                "DELIMITER" or "OUTPUT-DELIMITER" => DelimitedTextOptions.TryParseDelimiter(value, out _),
                _ => false
            };
            if (!isValid)
            {
                errorMessage = UiText.Format(UiText.InvalidFormatOptionError, pair);
                return false;
            }

            target[name] = value;
        }

        errorMessage = null;
        return true;
    }

    /// <summary>A semicolon separates two options, unless it is the value of one.</summary>
    [GeneratedRegex("(?<!=);", RegexOptions.CultureInvariant)]
    private static partial Regex FormatOptionPairs();
}