using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using mk.dev.runner.core.Native;
using mk.dev.runner.core.Remote;
using mk.helpers;

namespace mk.dev.runner.cli
{
    // Data goes to stdout, messages to stderr. No colour when piped, with NO_COLOR set, or with --no-color.
    internal static class Output
    {
        private const uint VirtualTerminal = 0x0004;

        // relaxed so text like "> node" or "don't" stays readable
        private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

        public static readonly JsonSerializerOptions OneLine = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

        public static bool Json { get; private set; }
        public static bool Color { get; private set; }
        public static bool IsTerminal => !Console.IsOutputRedirected;

        public static void Init(CliArgs a)
        {
            Json = a.Has("json");
            Color = IsTerminal && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("NO_COLOR")) && !a.Has("no-color") && EnableColor();
        }

        // Windows consoles only show colour codes once asked to.
        private static bool EnableColor()
        {
            var handle = Win32.GetStdHandle(-11);
            return Win32.GetConsoleMode(handle, out var mode) && ((mode & VirtualTerminal) != 0 || Win32.SetConsoleMode(handle, mode | VirtualTerminal));
        }

        public static void Line(string text = "")
        {
            Console.Out.WriteLine(Color ? text : text.StripAnsi());
        }

        public static void Note(string text)
        {
            Console.Error.WriteLine(text);
        }


        public static void Write(JsonNode? node)
        {
            Console.Out.WriteLine(node?.ToJsonString(Indented) ?? "null");
        }

        // The reply without its "ok" marker, for --json.
        public static void WriteReply(JsonObject reply)
        {
            var copy = (JsonObject)reply.DeepClone();
            copy.Remove("ok");
            Write(copy);
        }

        public static string Paint(string text, string code)
        {
            return Color ? $"\x1b[{code}m{text}\x1b[0m" : text;
        }

        public static string Dim(string text)
        {
            return Paint(text, "2");
        }

        public static string Bold(string text)
        {
            return Paint(text, "1");
        }

        public static string Good(string text)
        {
            return Paint(text, "32");
        }

        public static string Bad(string text)
        {
            return Paint(text, "91");
        }

        public static string Info(string text)
        {
            return Paint(text, "36");
        }

        public static string Warn(string text)
        {
            return Paint(text, "33");
        }

        // Asks in a terminal; elsewhere --yes is the only way through.
        public static void Confirm(CliArgs a, string question)
        {
            if (a.Has("yes"))
                return;
            if (Console.IsInputRedirected || !IsTerminal)
                throw new RemoteError(ExitCodes.Refused, $"{question} Add --yes to go ahead.");
            Console.Error.Write($"{question} [y/N] ");
            var answer = Console.ReadLine()?.Trim();
            if (!string.Equals(answer, "y", StringComparison.OrdinalIgnoreCase) && !string.Equals(answer, "yes", StringComparison.OrdinalIgnoreCase))
                throw new RemoteError(ExitCodes.Refused, "Nothing changed.");
        }
    }
}
