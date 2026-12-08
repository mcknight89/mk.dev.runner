namespace mk.dev.runner.core.Remote
{
    // A failure to report to the command line, with its exit code.
    public sealed class RemoteError : Exception
    {
        public RemoteError(int code, string message) : base(message)
        {
            Code = code;
        }

        public int Code { get; }
    }
}
