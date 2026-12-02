namespace mk.dev.runner.core.Logs
{
    public sealed record RunLog(string Path, DateTime Started, bool Crashed);
}
