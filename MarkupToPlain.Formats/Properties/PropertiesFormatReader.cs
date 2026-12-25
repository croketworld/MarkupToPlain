using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Core.Documents;
using MarkupToPlain.Core.Documents.Blocks;
using MarkupToPlain.Core.Documents.Inline;
using MarkupToPlain.Core.Formats;

namespace MarkupToPlain.Formats.Properties;

/// <summary>Reads Java <c>.properties</c> files including line continuations and <c>\uXXXX</c> escapes.</summary>
public sealed class PropertiesFormatReader : IFormatReader
{
    /// <summary>Gets the canonical descriptor for Java Properties.</summary>
    public static FormatDescriptor PropertiesDescriptor { get; } = new(
        new FormatIdentifier("properties"),
        "Java Properties",
        FormatStatus.Partial,
        FormatCapabilities.Read | FormatCapabilities.Write | FormatCapabilities.Clean,
        [".properties"],
        ["text/x-java-properties"],
        "Java Properties specification subset",
        "Supports comments, =/: delimiters, line continuations, and \\uXXXX escapes.");

    /// <inheritdoc />
    public FormatDescriptor Descriptor => PropertiesDescriptor;

    /// <inheritdoc />
    public async Task<FormatReadResult> ReadAsync(
        FormatInput input,
        ConversionOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();

        var text = await FormatInputTextReader.ReadTextAsync(input, options, cancellationToken).ConfigureAwait(false);
        var entries = new List<KeyValuePair<string, StructuredValue>>();
        var blocks = new List<BlockNode>();

        using var reader = new StringReader(text);
        var logical = new StringBuilder();
        while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } rawLine)
        {
            ProcessPropertiesLine(rawLine, logical, entries, blocks);
        }

        var structured = StructuredValue.FromObject(entries);
        return new FormatReadResult(new Document(blocks, new DocumentMetadata(sourceFormat: PropertiesDescriptor.Id), structuredData: structured));
    }

    private static void ProcessPropertiesLine(
        string rawLine,
        StringBuilder logical,
        List<KeyValuePair<string, StructuredValue>> entries,
        List<BlockNode> blocks)
    {
        var trimmedStart = rawLine.TrimStart();
        if (logical.Length == 0 &&
            (trimmedStart.Length == 0 ||
             trimmedStart.StartsWith('#', StringComparison.Ordinal) ||
             trimmedStart.StartsWith('!', StringComparison.Ordinal)))
        {
            return;
        }

        if (HasTrailingUnescapedBackslash(rawLine))
        {
            logical.Append(trimmedStart[..^1]);
            return;
        }

        logical.Append(trimmedStart);
        var fullLine = logical.ToString();
        logical.Clear();
        RecordLogicalProperty(fullLine, entries, blocks);
    }

    private static void RecordLogicalProperty(
        string fullLine,
        List<KeyValuePair<string, StructuredValue>> entries,
        List<BlockNode> blocks)
    {
        var sepIndex = FindSeparator(fullLine);
        if (sepIndex < 0)
        {
            var singleKey = Unescape(fullLine.Trim());
            entries.Add(new KeyValuePair<string, StructuredValue>(singleKey, StructuredValue.FromString(string.Empty)));
            blocks.Add(new ParagraphNode([new TextRunNode(singleKey)]));
            return;
        }

        // A space also ends the name, and one sign may follow it.
        var key = Unescape(fullLine[..sepIndex]);
        var rest = fullLine[sepIndex..].TrimStart();
        var val = Unescape(rest.StartsWith('=', StringComparison.Ordinal) || rest.StartsWith(':', StringComparison.Ordinal) ? rest[1..].TrimStart() : rest);        entries.Add(new KeyValuePair<string, StructuredValue>(key, StructuredValue.FromString(val)));
        blocks.Add(new ParagraphNode([new TextRunNode(string.Concat(key, " = ", val))]));
    }

    private static bool HasTrailingUnescapedBackslash(string line)
    {
        var count = 0;
        for (var i = line.Length - 1; i >= 0 && line[i] == '\\'; i--)
        {
            count++;
        }

        return (count & 1) == 1;
    }

    private static int FindSeparator(string line)
    {
        var i = 0;
        while (i < line.Length && !IsSeparatorAt(line, ref i))
        {
            i++;
        }

        return i < line.Length ? i : -1;
    }

    private static bool IsSeparatorAt(string line, ref int index)
    {
        if (line[index] == '\\')
        {
            index++;
            return false;
        }

        return line[index] is '=' or ':' or ' ' or '\t' or '\f';
    }

    private static string Unescape(string value)
    {
        var sb = new StringBuilder(value.Length);
        for (var i = 0; i < value.Length; i++)
        {
            AppendUnescapedToken(value, ref i, sb);
        }

        return sb.ToString();
    }

    private static void AppendUnescapedToken(string value, ref int index, StringBuilder sb)
    {
        if (value[index] != '\\' || index + 1 >= value.Length)
        {
            sb.Append(value[index]);
            return;
        }

        var next = value[++index];
        switch (next)
        {
            case 'n':
                sb.Append('\n');
                break;
            case 'r':
                sb.Append('\r');
                break;
            case 't':
                sb.Append('\t');
                break;
            case 'u' when index + 4 < value.Length:
                AppendUnicodeEscape(value, ref index, sb);
                break;
            default:
                sb.Append(next);
                break;
        }
    }

    private static void AppendUnicodeEscape(string value, ref int index, StringBuilder sb)
    {
        var hex = value.Substring(index + 1, 4);
        if (!int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code))
        {
            sb.Append("\\u");
            return;
        }

        sb.Append((char)code);
        index += 4;
    }
}
