using System;
using System.IO;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Formats;

namespace MarkupToPlain.CLI.Commands;

internal sealed class CliContext
{
    public CliContext(
        DocumentConversionEngine engine,
        TextReader input,
        TextWriter output,
        TextWriter error,
        Stream? rawInputStream = null,
        Stream? rawOutputStream = null)
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);

        Engine = engine;
        Input = input;
        Output = output;
        Error = error;
        RawInputStream = rawInputStream;
        RawOutputStream = rawOutputStream;
    }

    public DocumentConversionEngine Engine { get; }

    public TextReader Input { get; }

    public TextWriter Output { get; }

    public TextWriter Error { get; }

    public Stream? RawInputStream { get; }

    public Stream? RawOutputStream { get; }

    public static CliContext CreateConsole() =>
        new(
            FormatCatalog.CreateDefaultEngine(),
            Console.In,
            Console.Out,
            Console.Error,
            Console.OpenStandardInput(),
            Console.OpenStandardOutput());
}
