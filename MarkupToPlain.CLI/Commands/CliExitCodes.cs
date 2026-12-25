namespace MarkupToPlain.CLI.Commands;

internal static class CliExitCodes
{
    public const int Success = 0;
    public const int RuntimeError = 1;
    public const int ValidationOrLossFailure = 2;
    public const int InvalidUsage = 64;
}
