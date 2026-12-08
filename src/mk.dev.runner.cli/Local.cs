using System.Text.Json.Nodes;
using mk.dev.runner.core;
using mk.dev.runner.core.Remote;
using mk.helpers;

namespace mk.dev.runner.cli
{
    // This machine's choices, kept in the local file that's never committed: ports and which services are on.
    internal static class Local
    {
        public static readonly string[] Subs = ["show", "set"];

        public static int Run(CliArgs a)
        {
            return Commands.Sub(a, "local", Subs) switch
            {
                "show" => Show(a),
                _ => Set(a),
            };
        }

        private static int Show(CliArgs a)
        {
            a.Allow("local show");
            a.NoMoreWords("local show");
            var p = ProjectRef.Load(a);
            var list = new JsonArray();
            foreach (var s in p.Config.Services)
            {
                var port = p.PortOf(s);
                list.Add(new JsonObject
                {
                    ["key"] = s.Key,
                    ["enabled"] = p.IsEnabled(s),
                    ["port"] = port,
                    ["localPort"] = port != s.DefaultPort ? port : null,
                });
            }
            if (Output.Json)
            {
                Output.Write(new JsonObject { ["file"] = p.LocalPath, ["services"] = list });
                return ExitCodes.Ok;
            }
            Output.Line(Output.Dim(p.LocalPath));
            var width = p.Config.Services.Select(s => s.Key.Length).DefaultIfEmpty(0).Max();
            foreach (var s in list.OfType<JsonObject>())
            {
                var on = s["enabled"].ReadBool() == true ? Output.Good("on ") : Output.Warn("off");
                var port = s["localPort"].ReadInt() is int local ? $"port {local} (this machine)" : s["port"].ReadInt() is int n ? Output.Dim($"port {n}") : "";
                Output.Line($"  {s["key"].ReadString()!.PadRight(width)}  {on}  {port}");
            }
            return ExitCodes.Ok;
        }

        private static int Set(CliArgs a)
        {
            a.Allow("local set", "port", "unset", "dry-run");
            var word = a.Need("a service");
            a.NoMoreWords("local set");
            var unset = a.Values("unset");
            if (unset.Any(u => u != "port"))
                throw new RemoteError(ExitCodes.Usage, "local set can only --unset port.");
            if (!a.Has("port") && unset.Count == 0)
                throw new RemoteError(ExitCodes.Usage, "Give --port <n> or --unset port.");
            var port = a.Has("port") ? Services.Port(a, "port") : null;
            var p = ProjectRef.Load(a);
            var key = Services.Find(p, word).Key;
            var done = port == null ? $"{key} uses the config's port again on this machine." : $"{key} uses port {port} on this machine.";
            return Edits.Apply(a, p, done, project => project.SetLocalPort(Services.Find(project, key), port), touchesConfig: false);
        }

        public static int Enable(CliArgs a, bool on)
        {
            var command = on ? "enable" : "disable";
            a.Allow(command, "section");
            if (a.Words.Count + a.Values("section").Count == 0)
                throw new RemoteError(ExitCodes.Usage, $"Say which services, e.g. devrunner {command} api. Use 'all' for every service.");
            var request = ProjectRef.Request("enable", a);
            request["on"] = on;
            var changed = (ProjectRef.Send(request)["services"] as JsonArray ?? []).Select(x => x.ReadString()).OfType<string>().ToList();
            if (Output.Json)
                Output.Write(new JsonObject { ["changed"] = new JsonArray(changed.Select(k => (JsonNode?)k).ToArray()) });
            else if (changed.Count == 0)
                Output.Line(on ? "Already on." : "Already off.");
            else
                Output.Line($"{(on ? "Turned on" : "Turned off")}: {string.Join(", ", changed)}.");
            return ExitCodes.Ok;
        }
    }
}
