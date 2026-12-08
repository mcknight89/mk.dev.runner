using mk.dev.runner.core.Remote;

namespace mk.dev.runner.cli
{
    internal static class Commands
    {
        public static int Run(CliArgs a)
        {
            var command = a.Next();
            // on its own: the project's status, or help outside a project (kept free for an interactive mode later)
            if (command == null)
                return a.Has("help") || !InProject(a) ? Help.Show(null) : Everyday.Status(a);
            if (command == "help")
                return Help.Show(a.Next());
            if (a.Has("help"))
                return Help.Show(command);
            return command switch
            {
                "status" or "ps" => Everyday.Status(a),
                "start" or "stop" or "restart" => Everyday.Run(a, command),
                "wait" => Everyday.Wait(a),
                "logs" => Logs.Show(a),
                "runs" => Logs.Runs(a),
                "url" => Everyday.Url(a),
                "open" => Everyday.Open(a),
                "init" => Init.Run(a),
                "projects" => Projects.List(a),
                "project" => Projects.Run(a),
                "service" => Services.Run(a),
                "section" => Sections.Run(a),
                "config" => ConfigCommands.Run(a),
                "local" => Local.Run(a),
                "enable" or "disable" => Local.Enable(a, command == "enable"),
                "env" => Env.Run(a),
                "doctor" => Doctor.Run(a),
                "app" => AppCommands.Run(a),
                "version" => AppCommands.Version(a),
                "completion" => Completion.Script(a),
                "__complete" => Completion.Complete(a),
                "mcp" => Mcp.Run(a),
                _ => throw new RemoteError(ExitCodes.Usage, $"Unknown command '{command}'. Run devrunner help."),
            };
        }

        private static bool InProject(CliArgs a)
        {
            try
            {
                ProjectRef.Resolve(a);
                return true;
            }
            catch (RemoteError e) when (e.Code == ExitCodes.NotFound)
            {
                return false;
            }
        }

        // For commands with sub-commands: the next word, or a usage error listing them.
        public static string Sub(CliArgs a, string command, params string[] subs)
        {
            var sub = a.Next();
            if (sub == null || !subs.Contains(sub))
                throw new RemoteError(ExitCodes.Usage, (sub == null ? $"devrunner {command} needs one of: " : $"devrunner {command} has no '{sub}'. Use one of: ")
                                                       + string.Join(", ", subs) + ".");
            return sub;
        }
    }
}
