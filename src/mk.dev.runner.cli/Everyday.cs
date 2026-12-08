using System.Diagnostics;
using System.Text.Json.Nodes;
using mk.dev.runner.core;
using mk.dev.runner.core.Remote;
using mk.helpers;

namespace mk.dev.runner.cli
{
    // status, start, stop, restart, wait, url, open
    internal static class Everyday
    {
        public static int Status(CliArgs a)
        {
            a.Allow("status", "section");
            var request = ProjectRef.Request("status", a);
            var project = request["project"]!.ToString();
            var reply = ProjectRef.Send(request);
            if (Output.Json)
            {
                Output.WriteReply(reply);
                return ExitCodes.Ok;
            }
            var services = ServiceList(reply);
            var running = services.Count(s => s["state"].ReadString() == "running");
            var memory = services.Sum(s => (s["memory"] as JsonValue)?.GetValue<long>() ?? 0);
            Output.Line($"{Output.Bold(reply["name"].ReadString() ?? project)}  {Output.Dim($"{running}/{services.Count} running" + (memory > 0 ? $" · {Format.Bytes(memory)}" : ""))}");
            var width = services.Select(s => Name(s).Length).DefaultIfEmpty(0).Max();
            // in the project's section order, with services in no section ("Other") last, as the window shows them
            var order = (reply["sections"] as JsonArray ?? []).Select(x => x.ReadString()).OfType<string>().ToList();
            var sections = services.Select(s => s["section"].ReadString() ?? "").Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(n => SectionRank(order, n)).ToList();
            var showSections = sections.Count > 1 || sections.Any(s => s.Length > 0);
            foreach (var section in sections)
            {
                if (showSections)
                    Output.Line(Output.Dim(section.Length > 0 ? section : Targets.OtherSection));
                foreach (var s in services.Where(s => (s["section"].ReadString() ?? "") == section))
                    Output.Line("  " + ServiceLine(s, width));
            }
            if (services.Count == 1)
                Detail(services[0]);
            return ExitCodes.Ok;
        }

        private static int SectionRank(List<string> order, string section)
        {
            if (section.Length == 0)
                return int.MaxValue;
            var i = order.FindIndex(o => o.Equals(section, StringComparison.OrdinalIgnoreCase));
            return i >= 0 ? i : int.MaxValue - 1;
        }

        private static string ServiceLine(JsonObject s, int width)
        {
            var state = s["state"].ReadString() ?? "";
            var deaf = s["notResponding"].ReadBool() == true;
            var dot = state switch
            {
                "running" when deaf => Output.Warn("●"),
                "running" => Output.Good("●"),
                "crashed" or "failed" => Output.Bad("●"),
                "disabled" or "stopped" => Output.Dim("○"),
                _ => Output.Info("◌"),
            };
            var parts = new List<string> { StateText(s).PadRight(16) };
            if ((s["memory"] as JsonValue)?.GetValue<long>() is long mem and > 0)
                parts.Add($"{Format.Bytes(mem),9}  {s["cpu"]?.ToString() ?? "0"}%".PadRight(17));
            else
                parts.Add(new string(' ', 17));
            if (s["port"].ReadInt() is { } port)
                parts.Add($":{port}");
            if (s["startedAt"] is JsonValue at && state == "running")
                parts.Add(Output.Dim("up " + Format.Duration(DateTime.Now - at.GetValue<DateTime>())));
            return $"{dot} {Name(s).PadRight(width)}  {string.Join(" ", parts).TrimEnd()}";
        }

        private static string StateText(JsonObject s)
        {
            var state = s["state"].ReadString() ?? "";
            if (state == "running" && s["notResponding"].ReadBool() == true)
                return "not responding";
            return state;
        }

        private static void Detail(JsonObject s)
        {
            if (s["problem"].ReadString() is { } problem && s["state"].ReadString() != "running")
                Output.Line("  " + Output.Bad(problem));
            if (s["notResponding"].ReadBool() == true && s["problem"].ReadString() is { } why)
                Output.Line("  " + Output.Warn(why));
            if (s["url"].ReadString() is { } url)
                Output.Line($"  {Output.Dim("url")}        {url}");
            if (s["pid"].ReadInt() is { } pid)
                Output.Line($"  {Output.Dim("pid")}        {pid}");
            if (s["container"].ReadString() is { } container)
                Output.Line($"  {Output.Dim("container")}  {container}");
            if (s["enabled"].ReadBool() == false)
                Output.Line(Output.Dim("  Disabled on this machine: devrunner enable " + s["key"].ReadString()));
        }

        public static int Run(CliArgs a, string action)
        {
            a.Allow(action, "section", "wait", "timeout");
            var request = ProjectRef.Request("run", a);
            request["action"] = action;
            var reply = ProjectRef.Send(request);
            var project = request["project"]!.ToString();
            var keys = Keys(reply["services"]);
            // only worth saying when a disabled service was asked for by name
            var named = action != "stop" && a.Words.Count + a.Values("section").Count > 0;
            foreach (var skipped in named ? Keys(reply["skipped"]) : [])
                Output.Note($"{skipped} is disabled on this machine, so it was left off. Turn it on with: devrunner enable {skipped}");
            if (keys.Count == 0)
            {
                if (Output.Json)
                    Output.WriteReply(reply);
                else
                    Output.Note($"Nothing to {action}.");
                return ExitCodes.Ok;
            }
            if (a.Has("wait") && action != "stop")
                return WaitFor(a, project, keys);
            if (Output.Json)
                Output.WriteReply(reply);
            else
                Output.Line($"{action switch { "start" => "Starting", "stop" => "Stopped", _ => "Restarting" }} {string.Join(", ", keys)}.");
            return ExitCodes.Ok;
        }

        public static int Wait(CliArgs a)
        {
            a.Allow("wait", "section", "timeout");
            var request = ProjectRef.Request("status", a);
            var reply = ProjectRef.Send(request);
            var keys = ServiceList(reply).Where(s => s["enabled"].ReadBool() != false).Select(s => s["key"].ReadString()!).ToList();
            if (keys.Count == 0)
            {
                if (Output.Json)
                    Output.Write(new JsonObject { ["services"] = new JsonArray() });
                else
                    Output.Note("Nothing to wait for: every service named is disabled.");
                return ExitCodes.Ok;
            }
            return WaitFor(a, request["project"]!.ToString(), keys);
        }

        // Done when all are running; fails at the first crash, a failed health check, or the timeout.
        private static int WaitFor(CliArgs a, string project, List<string> keys)
        {
            var started = DateTime.Now;
            int? timeout = a.Int("timeout");
            var stoppedFor = 0;
            while (true)
            {
                var reply = AppLink.Send(ProjectRef.Request("status", project, keys));
                timeout ??= reply["startTimeoutSec"].ReadInt() ?? 90;
                var services = ServiceList(reply);
                var failed = services.Where(s => s["state"].ReadString() is "crashed" or "failed" || s["state"].ReadString() == "running" && s["notResponding"].ReadBool() == true).ToList();
                if (failed.Count > 0)
                    return WaitFailed(project, services, failed, null);
                if (services.All(s => s["state"].ReadString() == "running"))
                {
                    if (Output.Json)
                        Output.Write(new JsonObject { ["services"] = new JsonArray(services.Select(s => (JsonNode)Summary(s)).ToArray()) });
                    else
                        foreach (var s in services)
                            Output.Line($"{Output.Good("✓")} {Name(s)} running" + (s["url"].ReadString() is { } url ? $"  {Output.Dim(url)}" : ""));
                    return ExitCodes.Ok;
                }
                // a service still stopped after a couple of seconds isn't being started by anything
                var stopped = services.Where(s => s["state"].ReadString() is "stopped" or "disabled").ToList();
                stoppedFor = stopped.Count > 0 ? stoppedFor + 1 : 0;
                if (stoppedFor > 4)
                    return WaitFailed(project, services, stopped, "isn't running", startHint: true);
                if ((DateTime.Now - started).TotalSeconds > timeout)
                    return WaitFailed(project, services, services.Where(s => s["state"].ReadString() != "running").ToList(), $"still not running after {timeout}s");
                Thread.Sleep(500);
            }
        }

        // what describes each bad service; null shows its state
        private static int WaitFailed(string project, List<JsonObject> all, List<JsonObject> bad, string? what, bool startHint = false)
        {
            if (Output.Json)
            {
                Output.Write(new JsonObject
                {
                    ["failed"] = new JsonArray(bad.Select(s => (JsonNode)Summary(s)).ToArray()),
                    ["services"] = new JsonArray(all.Select(s => (JsonNode)Summary(s)).ToArray()),
                });
                return ExitCodes.Failed;
            }
            foreach (var s in bad)
            {
                var state = StateText(s);
                Output.Line($"{Output.Bad("✗")} {Name(s)} {what ?? state}" + (s["problem"].ReadString() is { } p ? $": {p}" : ""));
                foreach (var line in Logs.ErrorLines(project, s["key"].ReadString()!))
                    Output.Line("    " + line);
                if (startHint)
                    Output.Line(Output.Dim($"    Start it with: devrunner start {s["key"].ReadString()} --wait"));
            }
            return ExitCodes.Failed;
        }

        private static JsonObject Summary(JsonObject s)
        {
            return new JsonObject
            {
                ["key"] = s["key"]?.DeepClone(),
                ["state"] = StateText(s),
                ["problem"] = s["problem"]?.DeepClone(),
                ["url"] = s["url"]?.DeepClone(),
            };
        }

        public static int Url(CliArgs a)
        {
            a.Allow("url", "open", "section");
            var reply = ProjectRef.Send(ProjectRef.Request("status", a));
            var services = ServiceList(reply).Where(s => s["url"].ReadString() != null).ToList();
            if (services.Count == 0)
                throw new RemoteError(ExitCodes.NotFound, "No address: give the service a port or a url.");
            if (Output.Json)
                Output.Write(new JsonObject(services.Select(s => KeyValuePair.Create(s["key"].ReadString()!, (JsonNode?)s["url"].ReadString()))));
            else if (services.Count == 1)
                Output.Line(services[0]["url"].ReadString()!);
            else
                foreach (var s in services)
                    Output.Line($"{s["key"].ReadString()}  {s["url"].ReadString()}");
            if (a.Has("open"))
                foreach (var s in services)
                    Process.Start(new ProcessStartInfo(s["url"].ReadString()!) { UseShellExecute = true })?.Dispose();
            return ExitCodes.Ok;
        }

        public static int Open(CliArgs a)
        {
            a.Allow("open");
            ProjectRef.Send(ProjectRef.Request("open", a));
            if (Output.Json)
                Output.Write(new JsonObject());
            return ExitCodes.Ok;
        }

        public static List<JsonObject> ServiceList(JsonObject reply)
        {
            return (reply["services"] as JsonArray)?.OfType<JsonObject>().ToList() ?? [];
        }

        private static List<string> Keys(JsonNode? list)
        {
            return (list as JsonArray)?.Select(k => k.ReadString()).OfType<string>().ToList() ?? [];
        }

        // started and not stopped since (it may still be starting)
        public static bool IsActive(JsonObject s)
        {
            return s["state"].ReadString() is not ("stopped" or "disabled" or "crashed" or "failed");
        }

        public static string Name(JsonObject s)
        {
            return s["name"].ReadString() ?? s["key"].ReadString() ?? "";
        }
    }
}
