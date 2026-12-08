using mk.dev.runner.core.Remote;

namespace mk.dev.runner.cli
{
    internal static class Help
    {
        private const string Overview = """
            devrunner: control Dev Runner from a terminal or script.

            Inside a project folder every command works on that project's .dev.json; elsewhere add --project <name>.
            A target is a service key or name, a section, all, a wildcard ('admin*'), or several split by commas.
            With no target, start, stop, restart, status, wait and logs work on the whole project.

            Everyday
              status [targets]            services, state, port, memory (alias: ps)
              start [targets] [--wait]    start; --wait waits until running
              stop [targets]              stop (containers too)
              restart [targets] [--wait]  restart
              wait [targets]              wait until running; fails on a crash or timeout
              logs [targets]              logs: --lines --errors --since --until --grep --follow --run
              runs <service>              earlier runs
              url [targets] [--open]      services' addresses
              open [service]              show the Dev Runner window on this project

            Projects
              init                        create .dev.json from what's in the folder
              projects                    the projects in Dev Runner
              project add|remove|rename|autostart

            Changing .dev.json
              service list|show|add|set|rename|move|remove
              section list|add|rename|move|remove|fold|unfold
              config show|get|set|unset|check|path

            This machine only
              enable|disable <targets>    on or off here
              local show|set
              env list|set|unset          variables (--private for this machine only)

            Other
              doctor                      check tools, Docker and ports
              app status|start            the Dev Runner app
              version
              completion powershell       tab completion
              mcp                         MCP server for AI assistants (Settings → AI assistants)

            Everywhere: --json for scripts, --project <name>, --no-color, --help.
            Exit codes: 0 done, 1 failed, 2 wrong command, 3 not found, 4 no Dev Runner, 5 refused.
            """;

        private static readonly Dictionary<string, string> Commands = new()
        {
            ["status"] = """
                devrunner status [targets] [--section <name>]
                  Each service's state, memory, CPU, port and uptime. With one service, also its address,
                  process and why it last failed.
                """,
            ["start"] = """
                devrunner start [targets] [--section <name>] [--wait] [--timeout <s>]
                  Starts the services (all of them if none named). Disabled services are left off.
                  --wait waits until they're running and fails with the error lines if one crashes.
                """,
            ["stop"] = """
                devrunner stop [targets] [--section <name>]
                  Stops the services (all of them if none named), containers too.
                """,
            ["restart"] = """
                devrunner restart [targets] [--section <name>] [--wait] [--timeout <s>]
                  Restarts the services. In managed dotnet mode it rebuilds first.
                """,
            ["wait"] = """
                devrunner wait [targets] [--section <name>] [--timeout <s>]
                  Waits until the services are running. Exit 1 if one crashes, stops answering,
                  isn't started, or the timeout passes (default: the project's startTimeoutSec, 90).
                """,
            ["logs"] = """
                devrunner logs [targets] [options]
                  -n, --lines <n>     how many lines (default 50, 0 for all)
                  --errors            only lines that look like errors
                  --since <when>      5m, 2h, 1d, or a time like 14:30
                  --until <when>
                  --grep <pattern>    lines matching (regex, any case)
                  -f, --follow        keep printing new lines
                  --run previous|<n>  an earlier run (numbers from devrunner runs)
                  --no-time           leave out the time
                """,
            ["runs"] = """
                devrunner runs <service>
                  The service's earlier runs, newest first. Read one with devrunner logs <service> --run <n>.
                """,
            ["url"] = """
                devrunner url [service] [--open]
                  Prints the address; --open opens it in the browser.
                """,
            ["open"] = """
                devrunner open [service]
                  Shows the Dev Runner window on this project, and that service's log.
                """,
            ["init"] = """
                devrunner init [folder] [--name <name>] [--dry-run] [--force]
                  Looks for .NET web and worker projects, package.json dev/start scripts and compose
                  files, writes .dev.json and adds the project to Dev Runner. --dry-run prints it
                  instead. --force replaces an existing .dev.json and keeps the old one as a .bak file.
                """,
            ["projects"] = """
                devrunner projects
                  The projects in Dev Runner and how many services are running.
                """,
            ["project"] = """
                devrunner project add [folder] [--name <name>]   add a project that has a .dev.json
                devrunner project remove [--yes]                 take it out of Dev Runner (files stay)
                devrunner project rename <new name>              the name Dev Runner shows
                devrunner project autostart on|off               start it when Dev Runner opens
                """,
            ["service"] = """
                devrunner service list
                devrunner service show <service>
                devrunner service add <key> --type <type> [fields]
                devrunner service set <service> [fields] [--unset <field>]
                devrunner service rename <service> <new-key>     or --name <display name>
                devrunner service move <service> --section <name> [--before|--after <service>]
                devrunner service remove <service> [--yes]

                Fields: --name --dir --port --url --section --color --script --cmd --arg (repeat)
                  --env K=V (repeat) --health port|http[:/path]|log:<pattern>|none|auto
                  --image --container-port --docker-arg (repeat) --compose-file --compose-service
                  --disabled / --enabled   --after/--before <service> (position, add only)
                Types: dotnet, npm, command, docker, compose.
                Every change is checked first; --dry-run shows it without saving.
                """,
            ["section"] = """
                devrunner section list
                devrunner section add <name> [--before|--after <section>]
                devrunner section rename <name> <new name>
                devrunner section move <name> --before|--after <section>
                devrunner section remove <name> [--yes]          its services move to Other
                devrunner section fold|unfold <name>             in the app, this machine only
                """,
            ["config"] = """
                devrunner config show                 the file, checked
                devrunner config get <path>           e.g. globals.dotnetMode or services.api.defaultPort
                devrunner config set <path> <value>   true/false/numbers/JSON are read as such
                devrunner config unset <path>
                devrunner config check                exit 5 with the problems if it isn't valid
                devrunner config path
                """,
            ["local"] = """
                devrunner local show                          this machine's choices
                devrunner local set <service> --port <n>      a port for this machine only
                devrunner local set <service> --unset port
                """,
            ["enable"] = """
                devrunner enable <targets>
                devrunner disable <targets>
                  Turns services on or off on this machine. Start all skips disabled ones.
                """,
            ["env"] = """
                devrunner env list [--service <s>] [--show-values]
                devrunner env set K=V [K=V…] [--service <s>] [--private]
                devrunner env unset K [K…] [--service <s>] [--private]
                  --private keeps it on this machine (never committed); its values are hidden unless
                  --show-values in a terminal.
                """,
            ["doctor"] = """
                devrunner doctor
                  Checks Dev Runner, dotnet, node, npm, Docker, and whether the project's ports are free.
                """,
            ["app"] = """
                devrunner app status
                devrunner app start     starts Dev Runner in the tray
                """,
            ["mcp"] = """
                devrunner mcp
                  Runs an MCP server on stdin/stdout so Claude and other AI assistants can use every
                  command as a tool. Connect it from Dev Runner's Settings → AI assistants, which also
                  sets what assistants may do (everything, read only, or nothing).
                """,
            ["version"] = """
                devrunner version
                  The versions of this command and of the running Dev Runner.
                """,
            ["completion"] = """
                devrunner completion powershell
                  Prints tab completion for PowerShell. Add it to your profile:
                    devrunner completion powershell | Out-String | Invoke-Expression
                """,
        };

        public static int Show(string? command)
        {
            if (command == null)
            {
                Output.Line(Overview);
                return ExitCodes.Ok;
            }
            var key = command switch
            {
                "ps" => "status",
                "disable" => "enable",
                _ => command,
            };
            if (!Commands.TryGetValue(key, out var text))
                throw new RemoteError(ExitCodes.Usage, $"No help for '{command}'. Run devrunner help.");
            Output.Line(text);
            return ExitCodes.Ok;
        }
    }
}
