using System.Globalization;
using System.Text.Json.Nodes;
using mk.dev.runner.core;
using mk.dev.runner.core.Remote;
using mk.helpers;

namespace mk.dev.runner.cli
{
    // The MCP tools: each one is a devrunner command, described for an AI and turned back into command words.
    internal static class McpTools
    {
        private sealed record Param(string Name, string Type, string Description, bool Required = false, bool Positional = false, string[]? Choices = null);

        // ReadActions: actions of a grouped tool that change nothing. A tool without actions is read only when Changes is false.
        private sealed record Tool(string Name, string Description, string[] Command, Param[] Params, bool Changes = false, string[]? ReadActions = null);

        private static readonly Param TargetsParam = new("targets", "array", "Service keys or names, section names, 'all', or wildcards like 'admin*'. Empty means the whole project.", Positional: true);
        private static readonly Param SectionsParam = new("section", "array", "Only these sections.");
        private static readonly Param DryRun = new("dry_run", "boolean", "Show the change as a diff without saving.");
        private static readonly Param Force = new("force", "boolean", "Save even though the file has comments (saving drops them).");

        private static readonly Tool[] All =
        [
            new("status", "Each service's state, memory, CPU, port and uptime. With one service: its address, process and last problem.", ["status"], [TargetsParam, SectionsParam]),
            new("start", "Start services. Disabled ones are left off. Use wait to wait until they're running; a crash fails with its error lines.", ["start"],
                [TargetsParam, SectionsParam, new("wait", "boolean", "Wait until running."), new("timeout", "integer", "Seconds to wait (default: the project's start timeout).")], Changes: true),
            new("stop", "Stop services, containers too.", ["stop"], [TargetsParam, SectionsParam], Changes: true),
            new("restart", "Restart services.", ["restart"],
                [TargetsParam, SectionsParam, new("wait", "boolean", "Wait until running."), new("timeout", "integer", "Seconds to wait.")], Changes: true),
            new("wait", "Wait until services are running; fails on a crash or timeout.", ["wait"], [TargetsParam, SectionsParam, new("timeout", "integer", "Seconds to wait.")]),
            new("logs", "Log lines from services, oldest first.", ["logs"],
            [
                TargetsParam, SectionsParam,
                new("lines", "integer", "How many lines from the end (default 50)."),
                new("errors", "boolean", "Only error lines."),
                new("since", "string", "From this time: '5m', '2h', '14:30' or a date."),
                new("until", "string", "Up to this time."),
                new("grep", "string", "Only lines matching this regular expression (case-insensitive)."),
                new("run", "string", "An earlier run: 'previous' or its number from the runs tool."),
            ]),
            new("runs", "A service's earlier runs, newest first, with how long each lasted and whether it crashed.", ["runs"],
                [new("service", "string", "Service key or name.", Required: true, Positional: true)]),
            new("url", "Services' addresses.", ["url"], [TargetsParam, SectionsParam]),
            new("open", "Show the Dev Runner window on this project, or on one service.", ["open"], [new("service", "string", "Service key or name.", Positional: true)]),
            new("projects", "The projects in Dev Runner, their config files and how many services are running.", ["projects"], []),
            new("init", "Create .dev.json for a folder from the .NET web/worker projects, package.json dev/start scripts and compose files in it, and add it to Dev Runner.", ["init"],
                [new("folder", "string", "The folder (default: the current one).", Positional: true), new("name", "string", "Project name."), DryRun,
                 new("force", "boolean", "Replace an existing .dev.json; the old one is kept as a .bak file.")], Changes: true),
            new("project", "Add, remove, rename or auto-start a project in Dev Runner. Removing keeps its files.", ["project"],
            [
                new("action", "string", "What to do.", Required: true, Positional: true, Choices: Projects.Subs),
                new("value", "string", "add: the folder; rename: the new name; autostart: 'on' or 'off'.", Positional: true),
                new("name", "string", "add: the name to show."),
            ], Changes: true),
            new("service", "Read or change the services in .dev.json. Types: dotnet, npm, docker, compose, command.", ["service"],
            [
                new("action", "string", "list, show, add, set, rename, move or remove.", Required: true, Positional: true, Choices: Services.Subs),
                new("service", "string", "The service key or name (the new key for add).", Positional: true),
                new("new_key", "string", "rename: the new key.", Positional: true),
                new("type", "string", "add/set: the service type.", Choices: Project.ServiceTypes),
                new("name", "string", "Display name."),
                new("dir", "string", "Folder, relative to the project."),
                new("port", "integer", "Port (defaultPort)."),
                new("url", "string", "Address to show, e.g. http://localhost:{port}/."),
                new("section", "string", "Section to put it in."),
                new("color", "string", "Colour of its log prefix."),
                new("script", "string", "npm: the package.json script (default dev)."),
                new("cmd", "string", "command: the program to run."),
                new("arg", "array", "Arguments, one per item."),
                new("env", "array", "Variables as K=V, one per item."),
                new("health", "string", "How to tell it's up: port, http, http:/path, log:<pattern>, none or auto."),
                new("image", "string", "docker: the image."),
                new("container_port", "integer", "docker: the port inside the container."),
                new("docker_arg", "array", "docker: extra docker run options, one per item."),
                new("compose_file", "string", "compose: the compose file."),
                new("compose_service", "string", "compose: the service name in the compose file."),
                new("before", "string", "add/move: put it before this service."),
                new("after", "string", "add/move: put it after this service."),
                new("unset", "array", "set: fields to clear."),
                DryRun, Force,
            ], Changes: true, ReadActions: ["list", "show"]),
            new("section", "Read or change the sections services are grouped into.", ["section"],
            [
                new("action", "string", "What to do.", Required: true, Positional: true, Choices: Sections.Subs),
                new("name", "string", "The section.", Positional: true),
                new("new_name", "string", "rename: the new name.", Positional: true),
                new("before", "string", "add/move: put it before this section."),
                new("after", "string", "add/move: put it after this section."),
                DryRun, Force,
            ], Changes: true, ReadActions: ["list"]),
            new("config", "Read or change any value in .dev.json by its path, e.g. globals.dotnetMode or services.api.defaultPort.", ["config"],
            [
                new("action", "string", "What to do.", Required: true, Positional: true, Choices: ConfigCommands.Subs),
                new("path", "string", "get/set/unset: the dotted path.", Positional: true),
                new("value", "string", "set: the value. true, false, null, numbers and JSON are read as such; anything else is text.", Positional: true),
                DryRun, Force,
            ], Changes: true, ReadActions: ["show", "check", "path", "get"]),
            new("enable", "Turn services on, on this machine only.", ["enable"], [TargetsParam, SectionsParam], Changes: true),
            new("disable", "Turn services off, on this machine only. Start all leaves them off.", ["disable"], [TargetsParam, SectionsParam], Changes: true),
            new("local", "This machine's own choices, never committed: which services are on and their ports.", ["local"],
            [
                new("action", "string", "What to do.", Required: true, Positional: true, Choices: Local.Subs),
                new("service", "string", "set: the service.", Positional: true),
                new("port", "integer", "set: a port for this machine only."),
                new("unset", "array", "set: ['port'] to go back to the config's port."),
                DryRun,
            ], Changes: true, ReadActions: ["show"]),
            new("env", "Environment variables. Shared ones live in .dev.json; private ones stay on this machine and their values are never shown.", ["env"],
            [
                new("action", "string", "What to do.", Required: true, Positional: true, Choices: Env.Subs),
                new("values", "array", "set: K=V items; unset: variable names.", Positional: true),
                new("service", "string", "For one service instead of the whole project."),
                new("private", "boolean", "This machine only."),
                DryRun, Force,
            ], Changes: true, ReadActions: ["list"]),
            new("doctor", "Check Dev Runner, the config, dotnet, node, npm, Docker, and whether ports are free.", ["doctor"], []),
            new("version", "Versions of devrunner and the Dev Runner app.", ["version"], []),
        ];

        private const string ProjectNote = "The project's name in Dev Runner, or a folder or .dev.json path. Leave out for the project in the current folder.";

        public static JsonArray List()
        {
            var list = new JsonArray();
            foreach (var t in All)
            {
                var props = new JsonObject();
                foreach (var p in t.Params)
                    props[p.Name] = Schema(p);
                if (t.Name is not ("projects" or "version" or "init"))
                    props["project"] = new JsonObject { ["type"] = "string", ["description"] = ProjectNote };
                var required = new JsonArray(t.Params.Where(p => p.Required).Select(p => (JsonNode?)p.Name).ToArray());
                list.Add(new JsonObject
                {
                    ["name"] = t.Name,
                    ["description"] = t.Description,
                    ["inputSchema"] = new JsonObject { ["type"] = "object", ["properties"] = props, ["required"] = required },
                    ["annotations"] = new JsonObject { ["readOnlyHint"] = !t.Changes },
                });
            }
            return list;
        }

        private static JsonObject Schema(Param p)
        {
            var o = new JsonObject { ["type"] = p.Type, ["description"] = p.Description };
            if (p.Type == "array")
                o["items"] = new JsonObject { ["type"] = "string" };
            if (p.Choices != null)
                o["enum"] = new JsonArray(p.Choices.Select(c => (JsonNode?)c).ToArray());
            return o;
        }

        // The command words for a call, and whether it changes anything.
        public static (List<string> Args, bool Changes) Build(string name, JsonObject? input)
        {
            var tool = All.FirstOrDefault(t => t.Name == name) ?? throw new RemoteError(ExitCodes.Usage, $"No tool called {name}.");
            input ??= [];
            var known = tool.Params.Select(p => p.Name).Append("project").ToHashSet();
            if (input.Select(kv => kv.Key).FirstOrDefault(k => !known.Contains(k)) is { } unknown)
                throw new RemoteError(ExitCodes.Usage, $"{name} has no '{unknown}'. It takes: {string.Join(", ", known)}.");
            var words = new List<string>();
            var options = new List<string>();
            foreach (var p in tool.Params)
            {
                var node = input[p.Name];
                if (node == null)
                {
                    if (p.Required)
                        throw new RemoteError(ExitCodes.Usage, $"{name} needs {p.Name}.");
                    continue;
                }
                var values = node is JsonArray arr ? arr.Select(Text).ToList() : [Text(node)];
                if (p.Positional)
                    words.AddRange(values);
                else if (p.Type == "boolean")
                {
                    if (node.ReadBool() == true)
                        options.Add("--" + Flag(p.Name));
                }
                else
                {
                    foreach (var v in values)
                        options.AddRange(["--" + Flag(p.Name), v]);
                }
            }
            if (input["project"] is { } project)
                options.AddRange(["--project", Text(project)]);
            var action = input["action"] is { } a ? Text(a) : null;
            // the AI has already decided; the remove commands would otherwise wait for a yes
            if (action == "remove")
                options.Add("--yes");
            var dryRun = input["dry_run"].ReadBool() == true;
            var changes = tool.Changes && !dryRun && (tool.ReadActions == null || !tool.ReadActions.Contains(action));
            // options first: after "--" every word is a value, even one starting with '-'
            List<string> args = [.. tool.Command, .. options, "--json", "--", .. words];
            return (args, changes);
        }

        private static string Flag(string name)
        {
            return name.Replace('_', '-');
        }

        private static string Text(JsonNode? node)
        {
            return node switch
            {
                JsonValue v when v.TryGetValue<string>(out var s) => s,
                JsonValue v when v.TryGetValue<double>(out var d) => d.ToString(CultureInfo.InvariantCulture),
                null => "",
                _ => node.ToJsonString(),
            };
        }
    }
}
