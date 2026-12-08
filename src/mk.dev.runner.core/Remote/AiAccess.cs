namespace mk.dev.runner.core.Remote
{
    // how much an AI assistant (devrunner mcp) may do, set in Dev Runner's Settings
    public static class AiAccess
    {
        public const string Off = "off";
        public const string Read = "read";
        public const string Full = "full";

        // app commands that change nothing. file edits are checked by devrunner mcp before it saves
        public static readonly string[] ReadOnly = ["ping", "projects", "status", "logs", "runs", "open"];

        // not set means full; anything unknown is treated as read only
        public static string Level(string? value)
        {
            if (value == null || value.Equals(Full, StringComparison.OrdinalIgnoreCase))
                return Full;
            return value.Equals(Off, StringComparison.OrdinalIgnoreCase) ? Off : Read;
        }

        // the reason an AI request is refused, or null when it's allowed
        public static string? Refusal(string? access, bool changes)
        {
            var level = Level(access);
            if (level == Off)
                return "AI access is off. It can be turned on in Dev Runner's Settings.";
            if (level == Read && changes)
                return "Dev Runner's AI access is set to Read only, so this can't change anything. It can be changed in Dev Runner's Settings.";
            return null;
        }
    }
}
