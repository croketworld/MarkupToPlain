using System;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace MarkupToPlain.CLI.Commands;

internal static class FormatsCommand
{
    private const string ExtensionSeparator = ", ";
    private static readonly CompositeFormat LineFormat = CompositeFormat.Parse("{0,-12} {1,-8} [{2}] {3} ({4})");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public static async Task<int> ExecuteAsync(
        CliOptions cli,
        CliContext context,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var descriptors = context.Engine.Registry.GetDescriptors();

        if (cli.Json)
        {
            var payload = descriptors.Select(static d => new
            {
                id = d.Id.Value,
                d.DisplayName,
                status = d.Status.ToString(),
                capabilities = d.Capabilities.ToString(),
                d.Extensions,
                d.MediaTypes,
                d.StandardVersion
            });
            await context.Output.WriteLineAsync(JsonSerializer.Serialize(payload, JsonOptions).AsMemory(), cancellationToken).ConfigureAwait(false);
            return CliExitCodes.Success;
        }

        for (var i = 0; i < descriptors.Count; i++)
        {
            var d = descriptors[i];
            var exts = string.Join(ExtensionSeparator, d.Extensions);
            var line = string.Format(CultureInfo.InvariantCulture, LineFormat, d.Id.Value, d.Status, d.Capabilities, d.DisplayName, exts);
            await context.Output.WriteLineAsync(line.AsMemory(), cancellationToken).ConfigureAwait(false);
        }

        return CliExitCodes.Success;
    }
}
