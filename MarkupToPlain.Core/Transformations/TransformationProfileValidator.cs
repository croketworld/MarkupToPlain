using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using MarkupToPlain.Core.Diagnostics;
using MarkupToPlain.Core.Resources;

namespace MarkupToPlain.Core.Transformations;

/// <summary>Validates and loads declarative JSON <see cref="TransformationProfile"/> definitions safely.</summary>
public static class TransformationProfileValidator
{
    private const string SupportedSchemaVersion = "1.0";
    private const int MaxRules = 64;
    private const string SchemaVersionProperty = "schemaVersion";
    private const string NameProperty = "name";
    private const string DefaultProfileName = "unnamed";
    private const string VariablesProperty = "variables";
    private const string RulesProperty = "rules";
    private const string OperationProperty = "operation";
    private const string ParametersProperty = "parameters";
    private const string NormalizeWhitespaceOperation = "NORMALIZE-WHITESPACE";
    private const string DropBlockOperation = "DROP-BLOCK";
    private const string ReplaceTextOperation = "REPLACE-TEXT";
    private const string KindParameter = "kind";
    private const string FindParameter = "find";

    /// <summary>Parses and validates a JSON transformation profile without executing arbitrary code.</summary>
    public static TransformationProfile? TryParseJson(
        string json,
        out IReadOnlyList<Diagnostic> diagnostics)
    {
        ArgumentNullException.ThrowIfNull(json);
        var issues = new List<Diagnostic>();

        using var doc = TryParseDocument(json, issues);
        if (doc is null)
        {
            diagnostics = issues;
            return null;
        }

        return BuildProfileFromRoot(doc.RootElement, issues, out diagnostics);
    }

    private static TransformationProfile? BuildProfileFromRoot(
        JsonElement root,
        List<Diagnostic> issues,
        out IReadOnlyList<Diagnostic> diagnostics)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            issues.Add(new Diagnostic(
                DiagnosticCodes.TransformationError,
                DiagnosticSeverity.Error,
                CoreStrings.ProfileRootMustBeObject));
            diagnostics = issues;
            return null;
        }

        var schemaVersion = GetOptionalString(root, SchemaVersionProperty) ?? SupportedSchemaVersion;
        if (!string.Equals(schemaVersion, SupportedSchemaVersion, StringComparison.Ordinal))
        {
            issues.Add(new Diagnostic(
                DiagnosticCodes.TransformationError,
                DiagnosticSeverity.Error,
                CoreStrings.Format(CoreStrings.UnsupportedProfileSchemaVersion, schemaVersion, SupportedSchemaVersion)));
        }

        var name = GetOptionalString(root, NameProperty) ?? DefaultProfileName;
        var variables = ReadStringDictionary(root, VariablesProperty, issues);
        var rules = ReadRules(root, issues);

        diagnostics = issues;
        if (HasErrors(issues))
        {
            return null;
        }

        return new TransformationProfile
        {
            SchemaVersion = schemaVersion,
            Name = name,
            Variables = variables,
            Rules = rules
        };
    }

    private static JsonDocument? TryParseDocument(string json, List<Diagnostic> issues)
    {
        try
        {
            return JsonDocument.Parse(json);
        }
        catch (JsonException ex)
        {
            issues.Add(new Diagnostic(
                DiagnosticCodes.TransformationError,
                DiagnosticSeverity.Error,
                CoreStrings.Format(CoreStrings.InvalidProfileJson, ex.Message)));
            return null;
        }
    }

    private static string? GetOptionalString(JsonElement obj, string propertyName)
    {
        if (obj.TryGetProperty(propertyName, out var prop) && prop.ValueKind == JsonValueKind.String)
        {
            return prop.GetString();
        }

        return null;
    }

    private static Dictionary<string, string> ReadStringDictionary(
        JsonElement obj,
        string propertyName,
        List<Diagnostic> issues)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!obj.TryGetProperty(propertyName, out var prop))
        {
            return result;
        }

        if (prop.ValueKind != JsonValueKind.Object)
        {
            issues.Add(new Diagnostic(
                DiagnosticCodes.TransformationError,
                DiagnosticSeverity.Error,
                CoreStrings.Format(CoreStrings.PropertyMustBeObject, propertyName)));
            return result;
        }

        foreach (var entry in prop.EnumerateObject())
        {
            ReadDictionaryEntry(entry, result, issues);
        }

        return result;
    }

    private static void ReadDictionaryEntry(JsonProperty entry, Dictionary<string, string> result, List<Diagnostic> issues)
    {
        if (entry.Value.ValueKind == JsonValueKind.String)
        {
            result[entry.Name] = entry.Value.GetString() ?? string.Empty;
            return;
        }

        issues.Add(new Diagnostic(
            DiagnosticCodes.TransformationError,
            DiagnosticSeverity.Error,
            CoreStrings.Format(CoreStrings.VariableMustBeString, entry.Name)));
    }

    private static List<TransformationRuleDefinition> ReadRules(JsonElement obj, List<Diagnostic> issues)
    {
        var rules = new List<TransformationRuleDefinition>();
        if (!obj.TryGetProperty(RulesProperty, out var rulesProp))
        {
            return rules;
        }

        if (rulesProp.ValueKind != JsonValueKind.Array)
        {
            issues.Add(new Diagnostic(
                DiagnosticCodes.TransformationError,
                DiagnosticSeverity.Error,
                CoreStrings.PropertyRulesMustBeArray));
            return rules;
        }

        if (rulesProp.GetArrayLength() > MaxRules)
        {
            issues.Add(new Diagnostic(
                DiagnosticCodes.TransformationError,
                DiagnosticSeverity.Error,
                CoreStrings.Format(CoreStrings.RuleCountExceedsLimit, MaxRules)));
            return rules;
        }

        foreach (var item in rulesProp.EnumerateArray())
        {
            ReadSingleRule(item, rules, issues);
        }

        return rules;
    }

    private static void ReadSingleRule(
        JsonElement item,
        List<TransformationRuleDefinition> rules,
        List<Diagnostic> issues)
    {
        if (item.ValueKind != JsonValueKind.Object)
        {
            issues.Add(new Diagnostic(
                DiagnosticCodes.TransformationError,
                DiagnosticSeverity.Error,
                CoreStrings.RuleEntryMustBeObject));
            return;
        }

        var op = GetOptionalString(item, OperationProperty);
        if (string.IsNullOrWhiteSpace(op))
        {
            issues.Add(new Diagnostic(
                DiagnosticCodes.TransformationError,
                DiagnosticSeverity.Error,
                CoreStrings.RuleRequiresOperation));
            return;
        }

        var parameters = ReadStringDictionary(item, ParametersProperty, issues);
        ValidateRule(op, parameters, issues);

        rules.Add(new TransformationRuleDefinition
        {
            Operation = op,
            Parameters = parameters
        });
    }

    private static void ValidateRule(string op, Dictionary<string, string> parameters, List<Diagnostic> issues)
    {
        var normalized = op.Trim().ToUpperInvariant();
        if (string.Equals(normalized, NormalizeWhitespaceOperation, StringComparison.Ordinal))
        {
            return;
        }

        if (string.Equals(normalized, DropBlockOperation, StringComparison.Ordinal))
        {
            ValidateDropBlockRule(parameters, issues);
            return;
        }

        if (string.Equals(normalized, ReplaceTextOperation, StringComparison.Ordinal))
        {
            ValidateReplaceTextRule(parameters, issues);
            return;
        }

        issues.Add(new Diagnostic(
            DiagnosticCodes.TransformationError,
            DiagnosticSeverity.Error,
            CoreStrings.Format(CoreStrings.UnsupportedTransformationOperation, op)));
    }

    private static void ValidateDropBlockRule(Dictionary<string, string> parameters, List<Diagnostic> issues)
    {
        if (!parameters.TryGetValue(KindParameter, out var kind) || string.IsNullOrWhiteSpace(kind))
        {
            issues.Add(new Diagnostic(
                DiagnosticCodes.TransformationError,
                DiagnosticSeverity.Error,
                CoreStrings.DropBlockRequiresParameterKind));
        }
    }

    private static void ValidateReplaceTextRule(Dictionary<string, string> parameters, List<Diagnostic> issues)
    {
        if (!parameters.TryGetValue(FindParameter, out var find) || string.IsNullOrEmpty(find))
        {
            issues.Add(new Diagnostic(
                DiagnosticCodes.TransformationError,
                DiagnosticSeverity.Error,
                CoreStrings.ReplaceTextRequiresParameterFind));
        }
    }

    private static bool HasErrors(List<Diagnostic> issues) =>
        issues.Any(static d => d.Severity == DiagnosticSeverity.Error);
}
