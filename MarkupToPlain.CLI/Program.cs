using System.Threading.Tasks;
using MarkupToPlain.CLI.Commands;

namespace MarkupToPlain.CLI;

internal static class Program
{
    private static Task<int> Main(string[] args)
    {
        var context = CliContext.CreateConsole();
        return CommandDispatcher.RunAsync(args, context);
    }
}
