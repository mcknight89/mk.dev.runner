using System.Globalization;
using mk.dev.runner.core.Remote;

namespace mk.dev.runner.cli
{
    // Words and --options. An option in WithValue takes the next word as its value; any other is a switch.
    internal sealed class CliArgs
    {
        private static readonly HashSet<string> WithValue =
        [
            "project", "lines", "since", "until", "grep", "run", "timeout", "name", "type", "dir", "port", "url", "section",
            "color", "script", "cmd", "arg", "env", "health", "image", "container-port", "docker-arg", "compose-file",
            "compose-service", "after", "before", "unset", "service", "current",
        ];

        private static readonly Dictionary<string, string> Short = new()
        {
            ["p"] = "project",
            ["n"] = "lines",
            ["f"] = "follow",
            ["y"] = "yes",
            ["h"] = "help",
        };

        private static readonly string[] Everywhere = ["json", "project", "help", "no-color"];

        private readonly Dictionary<string, List<string>> _values = [];
        private readonly HashSet<string> _switches = [];

        public List<string> Words { get; } = [];

        public static CliArgs Parse(string[] args)
        {
            var a = new CliArgs();
            for (var i = 0; i < args.Length; i++)
            {
                var arg = args[i];
                if (arg == "--")
                {
                    a.Words.AddRange(args[(i + 1)..]);
                    break;
                }
                string name;
                string? value = null;
                if (arg.StartsWith("--") && arg.Length > 2)
                {
                    name = arg[2..];
                    var eq = name.IndexOf('=');
                    if (eq >= 0)
                    {
                        value = name[(eq + 1)..];
                        name = name[..eq];
                    }
                }
                else if (arg.StartsWith('-') && arg.Length > 1 && !char.IsDigit(arg[1]))
                {
                    name = Short.TryGetValue(arg[1..], out var full) ? full
                        : throw new RemoteError(ExitCodes.Usage, $"Unknown option {arg}. Run devrunner help.");
                }
                else
                {
                    a.Words.Add(arg);
                    continue;
                }
                name = name.ToLowerInvariant();
                if (WithValue.Contains(name))
                {
                    if (value == null)
                    {
                        if (i + 1 >= args.Length)
                            throw new RemoteError(ExitCodes.Usage, $"--{name} needs a value.");
                        value = args[++i];
                    }
                    if (!a._values.TryGetValue(name, out var list))
                        a._values[name] = list = [];
                    list.Add(value);
                }
                else if (value != null)
                    throw new RemoteError(ExitCodes.Usage, $"--{name} doesn't take a value.");
                else
                    a._switches.Add(name);
            }
            return a;
        }

        public string? Next()
        {
            if (Words.Count == 0)
                return null;
            var w = Words[0];
            Words.RemoveAt(0);
            return w;
        }

        public string Need(string what)
        {
            return Next() ?? throw new RemoteError(ExitCodes.Usage, $"Missing {what}.");
        }

        public bool Has(string name)
        {
            return _switches.Contains(name) || _values.ContainsKey(name);
        }

        public string? Value(string name)
        {
            return _values.TryGetValue(name, out var list) ? list[^1] : null;
        }

        public List<string> Values(string name)
        {
            return _values.TryGetValue(name, out var list) ? list : [];
        }

        public int? Int(string name)
        {
            var v = Value(name);
            if (v == null)
                return null;
            return int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n >= 0
                ? n
                : throw new RemoteError(ExitCodes.Usage, $"--{name} needs a whole number, not '{v}'.");
        }

        // Refuses options the command doesn't know, so a typo isn't silently ignored.
        public void Allow(string command, params string[] names)
        {
            foreach (var name in _switches.Concat(_values.Keys))
                if (!names.Contains(name) && !Everywhere.Contains(name))
                    throw new RemoteError(ExitCodes.Usage, $"devrunner {command} doesn't take --{name}. Run devrunner {command} --help.");
        }

        public void NoMoreWords(string command)
        {
            if (Words.Count > 0)
                throw new RemoteError(ExitCodes.Usage, $"devrunner {command} doesn't take '{Words[0]}'. Run devrunner {command} --help.");
        }
    }
}
