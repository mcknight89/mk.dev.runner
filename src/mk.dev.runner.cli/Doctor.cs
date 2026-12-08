using System.Text.Json.Nodes;
using mk.dev.runner.core;
using mk.dev.runner.core.Config;
using mk.dev.runner.core.Native;
using mk.dev.runner.core.Remote;
using mk.dev.runner.core.Runtime;
using mk.helpers;

namespace mk.dev.runner.cli
{
    // Checks what a project needs: Dev Runner, a valid config, its tools, and free ports.
    internal static class Doctor
    {
        private sealed record Check(string What, string Result, bool Ok, bool Needed = true);

        public static int Run(CliArgs a)
        {
            a.Allow("doctor");
            a.NoMoreWords("doctor");
            var checks = new List<Check>();
            var ping = AppLink.TrySend(new JsonObject { ["cmd"] = "ping" });
            checks.Add(ping == null
                ? new Check("Dev Runner", "not running (commands start it when needed)", Ok: true)
                : new Check("Dev Runner", $"{ping["version"].ReadString()} running", Ok: true));

            Project? project = null;
            string? config = null;
            try
            {
                config = ProjectRef.ConfigPath(a);
            }
            catch (RemoteError e) when (e.Code == ExitCodes.NotFound)
            {
                checks.Add(new Check("Project", "none here", Ok: true));
            }
            if (config != null)
            {
                var problems = ConfigCommands.Problems(config, out project);
                checks.Add(problems.Count == 0
                    ? new Check("Config", config, Ok: true)
                    : new Check("Config", string.Join("; ", problems), Ok: false));
            }

            var kinds = project?.Config.Services.Where(project.IsEnabled).Select(s => s.Kind).ToHashSet() ?? [];
            checks.Add(Tool("dotnet", "dotnet", ["--version"], kinds.Contains(ServiceType.Dotnet)));
            checks.Add(Tool("node", "node", ["--version"], kinds.Contains(ServiceType.Npm)));
            checks.Add(Tool("npm", "cmd.exe", ["/d", "/c", "npm", "--version"], kinds.Contains(ServiceType.Npm)));
            var needsDocker = kinds.Contains(ServiceType.Docker) || kinds.Contains(ServiceType.Compose);
            var docker = Docker.NotReady();
            checks.Add(new Check("Docker", docker ?? "ready", docker == null || !needsDocker, needsDocker));

            if (project != null)
            {
                foreach (var s in project.Config.Services.Where(project.IsEnabled))
                {
                    if (!Directory.Exists(project.ServiceDir(s)))
                        checks.Add(new Check(s.Key, $"folder missing: {project.ServiceDir(s)}", Ok: false));
                }
                checks.AddRange(Ports(project));
            }

            Print(checks);
            return checks.Any(c => !c.Ok) ? ExitCodes.Failed : ExitCodes.Ok;
        }

        private static Check Tool(string name, string exe, string[] args, bool needed)
        {
            var r = ShortProcess.Run(exe, args, timeoutMs: 10000);
            if (r.Ok && r.Output.Length > 0)
                return new Check(name, r.Output.Split('\n')[0].Trim(), Ok: true, needed);
            return new Check(name, "not found", Ok: !needed, needed);
        }

        // Ports of services that aren't running should be free; a running service holds its own.
        private static IEnumerable<Check> Ports(Project p)
        {
            var reply = AppLink.TrySend(ProjectRef.Request("status", p.ConfigPath, []));
            var running = reply == null ? [] : Everyday.ServiceList(reply)
                .Where(Everyday.IsActive)
                .Select(s => s["key"].ReadString()).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var s in p.Config.Services.Where(p.IsEnabled))
            {
                if (p.PortOf(s) is not int port || running.Contains(s.Key))
                    continue;
                var pids = TcpListeners.PidsOnPort(port).Distinct().ToList();
                yield return pids.Count == 0
                    ? new Check($"{s.Key} port", $"{port} free", Ok: true)
                    : new Check($"{s.Key} port", $"{port} is taken by {string.Join(", ", pids.Select(ProjectRunner.ProcessName))}", Ok: false);
            }
        }

        private static void Print(List<Check> checks)
        {
            if (Output.Json)
            {
                Output.Write(new JsonArray(checks.Select(c => (JsonNode)new JsonObject
                {
                    ["check"] = c.What,
                    ["result"] = c.Result,
                    ["ok"] = c.Ok,
                    ["needed"] = c.Needed,
                }).ToArray()));
                return;
            }
            var width = checks.Max(c => c.What.Length);
            foreach (var c in checks)
            {
                var mark = !c.Ok ? Output.Bad("✗") : c.Needed ? Output.Good("✓") : Output.Dim("·");
                var text = c.Needed || !c.Ok ? c.Result : Output.Dim(c.Result + " (not needed here)");
                Output.Line($"{mark} {c.What.PadRight(width)}  {text}");
            }
        }
    }
}
