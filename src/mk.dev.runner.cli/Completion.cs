using System.Text.Json;
using mk.dev.runner.core;
using mk.dev.runner.core.Remote;

namespace mk.dev.runner.cli
{
    // Tab completion. The shell script calls "devrunner __complete --current=<word> -- <words before it>".
    internal static class Completion
    {
        private static readonly Dictionary<string, string[]> SubCommands = new()
        {
            ["project"] = Projects.Subs,
            ["service"] = Services.Subs,
            ["section"] = Sections.Subs,
            ["config"] = ConfigCommands.Subs,
            ["local"] = Local.Subs,
            ["env"] = Env.Subs,
            ["app"] = AppCommands.Subs,
            ["completion"] = ["powershell"],
        };

        private static readonly string[] CommandNames =
        [
            "status", "start", "stop", "restart", "wait", "logs", "runs", "url", "open", "init", "projects", "project",
            "service", "section", "config", "local", "enable", "disable", "env", "doctor", "app", "version", "completion", "mcp", "help",
        ];

        private static readonly string[] TakesTargets = ["status", "ps", "start", "stop", "restart", "wait", "logs", "runs", "url", "open", "enable", "disable"];

        private static readonly string[] Options =
        [
            "--json", "--project", "--help", "--no-color", "--wait", "--timeout", "--lines", "--errors", "--since", "--until", "--grep",
            "--follow", "--run", "--open", "--section", "--name", "--type", "--dir", "--port", "--url", "--color", "--script", "--cmd",
            "--arg", "--env", "--health", "--image", "--container-port", "--docker-arg", "--compose-file", "--compose-service",
            "--before", "--after", "--unset", "--service", "--private", "--show-values", "--dry-run", "--force", "--yes",
            "--no-time", "--enabled", "--disabled",
        ];

        private const string PowerShell = """
            Register-ArgumentCompleter -Native -CommandName devrunner -ScriptBlock {
                param($wordToComplete, $commandAst, $cursorPosition)
                $before = @($commandAst.CommandElements | Select-Object -Skip 1 | Where-Object { $_.Extent.EndOffset -lt $cursorPosition } | ForEach-Object { $_.ToString() })
                devrunner __complete "--current=$wordToComplete" -- @before | ForEach-Object {
                    [System.Management.Automation.CompletionResult]::new($_, $_, 'ParameterValue', $_)
                }
            }
            """;

        public static int Script(CliArgs a)
        {
            a.Allow("completion");
            var shell = a.Need("the shell (powershell)");
            a.NoMoreWords("completion");
            if (shell != "powershell")
                throw new RemoteError(ExitCodes.Usage, "Only powershell completion is available.");
            Output.Line(PowerShell);
            return ExitCodes.Ok;
        }

        public static int Complete(CliArgs a)
        {
            var current = a.Value("current") ?? "";
            foreach (var word in Words(a, current).Where(w => w.StartsWith(current, StringComparison.OrdinalIgnoreCase)))
                Output.Line(word);
            return ExitCodes.Ok;
        }

        private static IEnumerable<string> Words(CliArgs a, string current)
        {
            var before = a.Words;
            if (current.StartsWith('-'))
                return Options;
            var last = before.LastOrDefault();
            switch (last)
            {
                case "--type":
                    return Project.ServiceTypes;
                case "--color":
                    return Project.Colors;
                case "--section":
                    return FromConfig(a, p => p.SectionNames());
                case "--service" or "--before" or "--after":
                    return FromConfig(a, p => p.Config.Services.Select(s => s.Key));
            }
            var words = before.Where(w => !w.StartsWith('-')).ToList();
            if (words.Count == 0)
                return CommandNames;
            var command = words[0];
            if (command == "help")
                return words.Count == 1 ? CommandNames : [];
            if (SubCommands.TryGetValue(command, out var subs))
            {
                if (words.Count == 1)
                    return subs;
                if (command == "section" && words[1] != "add")
                    return FromConfig(a, p => p.SectionNames());
                if (command == "service" && words[1] is not ("list" or "add") && words.Count == 2)
                    return FromConfig(a, p => p.Config.Services.Select(s => s.Key));
                if (command == "local" && words[1] == "set" && words.Count == 2)
                    return FromConfig(a, p => p.Config.Services.Select(s => s.Key));
                return [];
            }
            if (TakesTargets.Contains(command))
                return FromConfig(a, p => p.Config.Services.Select(s => s.Key).Concat(p.SectionNames()).Append("all"));
            return [];
        }

        // From the config in this folder or above; nothing when there isn't one or it can't be read.
        private static IEnumerable<string> FromConfig(CliArgs a, Func<Project, IEnumerable<string>> pick)
        {
            try
            {
                return pick(Project.Load(ProjectRef.Resolve(a))).ToList();
            }
            catch (Exception e) when (e is RemoteError or IOException or JsonException or InvalidDataException or UnauthorizedAccessException)
            {
                return [];
            }
        }
    }
}
