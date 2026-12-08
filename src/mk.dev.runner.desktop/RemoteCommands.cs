using System.Text.Json.Nodes;
using System.Windows.Threading;
using mk.dev.runner.core;
using mk.dev.runner.core.Remote;
using mk.dev.runner.desktop.ViewModels;
using mk.helpers;

namespace mk.dev.runner.desktop
{
    // answers the devrunner command line. runner calls run on the pipe's thread, window lists on the UI thread
    internal sealed class RemoteCommands
    {
        private readonly MainViewModel _vm;
        private readonly Dispatcher _ui;
        private readonly Action _showWindow;

        public RemoteCommands(MainViewModel vm, Dispatcher ui, Action showWindow)
        {
            _vm = vm;
            _ui = ui;
            _showWindow = showWindow;
        }

        public JsonObject Handle(JsonObject req)
        {
            var cmd = req["cmd"].ReadString() ?? "";
            if (req["via"].ReadString() == "ai" && cmd != "ping"
                && AiAccess.Refusal(OnUi(() => _vm.Settings.AiAccess), !AiAccess.ReadOnly.Contains(cmd)) is { } refused)
                return RemoteReply.Fail(ExitCodes.Refused, refused);
            return cmd switch
            {
                "ping" => Ping(),
                "projects" => ProjectList(),
                "status" => Status(req),
                "run" => Run(req),
                "logs" => Logs(req),
                "runs" => Runs(req),
                "open" => Open(req),
                "reload" => Reload(req),
                "env-changed" => EnvChanged(req),
                "enable" => Enable(req),
                "project-add" => ProjectAdd(req),
                "project-remove" => ProjectRemove(req),
                "project-rename" => ProjectRename(req),
                "project-autostart" => ProjectAutoStart(req),
                "fold" => Fold(req),
                var other => RemoteReply.Fail(ExitCodes.Usage, $"Dev Runner doesn't know '{other}'. Update Dev Runner so it matches the command line."),
            };
        }

        private JsonObject Ping()
        {
            return RemoteReply.Ok(new JsonObject
            {
                ["app"] = App.AppName,
                ["version"] = _vm.Updates.CurrentVersion,
                ["dev"] = App.IsDev,
                ["pid"] = Environment.ProcessId,
                ["aiAccess"] = OnUi(() => _vm.Settings.AiAccess),
            });
        }

        private JsonObject ProjectList()
        {
            var list = OnUi(() => _vm.Projects.ToList());
            return RemoteReply.Ok(new JsonObject { ["projects"] = new JsonArray(list.Select(p => (JsonNode)ProjectInfo(p)).ToArray()) });
        }

        private JsonObject Status(JsonObject req)
        {
            var (p, added) = Find(req);
            var r = Runner(p);
            var data = ProjectInfo(p);
            data["sections"] = new JsonArray(r.Project.SectionNames().Select(n => (JsonNode?)n).ToArray());
            data["services"] = new JsonArray(Picked(req, r).Select(s => (JsonNode)ServiceInfo(r, s)).ToArray());
            return Reply(data, added);
        }

        private JsonObject Run(JsonObject req)
        {
            var (p, added) = Find(req);
            var r = Runner(p);
            var action = req["action"].ReadString();
            var picked = Picked(req, r);
            var all = picked.Count == r.Services.Count;
            var skipped = picked.Where(s => !r.IsEnabled(s)).ToList();
            var idx = picked.Where(r.IsEnabled).Select(s => s.Index).ToList();
            switch (action)
            {
                case "start" when all:
                    r.Start();
                    break;
                case "start":
                    r.StartServices(idx);
                    break;
                case "stop" when all:
                    r.StopAll();
                    break;
                case "stop":
                    r.StopServices(idx);
                    break;
                case "restart" when all && r.SessionActive:
                    r.RestartAll();
                    break;
                case "restart" when all:
                    r.Start();
                    break;
                case "restart":
                    foreach (var i in idx)
                        r.RestartService(i);
                    break;
                default:
                    throw new RemoteError(ExitCodes.Usage, $"Unknown action '{action}'.");
            }
            r.Flush();
            return Reply(new JsonObject
            {
                ["services"] = Keys(picked.Where(r.IsEnabled)),
                ["skipped"] = Keys(skipped),
            }, added);
        }

        // Each service's lines after the last one the caller has seen (all of them the first time).
        private JsonObject Logs(JsonObject req)
        {
            var (p, added) = Find(req);
            var r = Runner(p);
            var after = req["after"] as JsonObject;
            var services = new JsonArray();
            foreach (var s in Picked(req, r))
            {
                var lines = s.Logs.Since((after?[s.Key] as JsonValue)?.GetValue<long>() ?? 0, out var reset);
                services.Add(new JsonObject
                {
                    ["key"] = s.Key,
                    ["name"] = s.Name,
                    ["reset"] = reset,
                    ["lastSeq"] = s.Logs.LastSeq,
                    ["lines"] = new JsonArray(lines.Select(l => (JsonNode)new JsonObject
                    {
                        ["seq"] = l.Seq,
                        ["time"] = l.Time,
                        ["text"] = l.Text,
                    }).ToArray()),
                });
            }
            return Reply(new JsonObject { ["services"] = services }, added);
        }

        private JsonObject Runs(JsonObject req)
        {
            var (p, added) = Find(req);
            var r = Runner(p);
            var s = Picked(req, r).FirstOrDefault() ?? throw new RemoteError(ExitCodes.Usage, "Name one service.");
            var runs = r.RunsOf(s).Select(run => (JsonNode)new JsonObject
            {
                ["path"] = run.Path,
                ["started"] = run.Started,
                ["crashed"] = run.Crashed,
                ["current"] = string.Equals(run.Path, s.Logs.Path, StringComparison.OrdinalIgnoreCase),
            });
            return Reply(new JsonObject { ["key"] = s.Key, ["name"] = s.Name, ["runs"] = new JsonArray(runs.ToArray()) }, added);
        }

        private JsonObject Open(JsonObject req)
        {
            var (p, added) = Find(req);
            var service = Words(req["targets"]).Count > 0 ? Picked(req, Runner(p)).FirstOrDefault()?.Key : null;
            OnUi(() =>
            {
                _vm.Selected = p;
                if (service != null && p.Services.FirstOrDefault(s => s.Key == service) is { } svc)
                    p.SelectedService = svc;
                _showWindow();
                return true;
            });
            return Reply(new JsonObject(), added);
        }

        private JsonObject Reload(JsonObject req)
        {
            var (p, _) = Find(req, autoAdd: false);
            p.ReloadNow();
            return RemoteReply.Ok();
        }

        private JsonObject EnvChanged(JsonObject req)
        {
            var (p, _) = Find(req, autoAdd: false);
            var r = Runner(p);
            r.ApplyEnvChanges();
            r.Flush();
            return RemoteReply.Ok();
        }

        private JsonObject Enable(JsonObject req)
        {
            var (p, added) = Find(req);
            var r = Runner(p);
            var on = req["on"].ReadBool() ?? true;
            var changed = Picked(req, r).Where(s => r.IsEnabled(s) != on).ToList();
            foreach (var s in changed)
                r.ToggleService(s.Index);
            r.Flush();
            return Reply(new JsonObject { ["services"] = Keys(changed) }, added);
        }

        private JsonObject ProjectAdd(JsonObject req)
        {
            var path = req["path"].ReadString() ?? throw new RemoteError(ExitCodes.Usage, "No folder or file given.");
            var p = OnUi(() => _vm.AddProjectFile(path, req["name"].ReadString()));
            return RemoteReply.Ok(ProjectInfo(p));
        }

        private JsonObject ProjectRemove(JsonObject req)
        {
            var (p, _) = Find(req, autoAdd: false);
            if (p.Runner?.SessionActive == true)
                throw new RemoteError(ExitCodes.Refused, $"{p.Name} is running. Stop it first (devrunner stop).");
            OnUi(() =>
            {
                _vm.RemoveProjectNow(p);
                return true;
            });
            return RemoteReply.Ok(new JsonObject { ["name"] = p.Name });
        }

        private JsonObject ProjectRename(JsonObject req)
        {
            var (p, _) = Find(req, autoAdd: false);
            var name = req["name"].ReadString()?.Trim();
            if (string.IsNullOrEmpty(name))
                throw new RemoteError(ExitCodes.Usage, "No new name given.");
            if (!OnUi(() => p.TryRename(name)))
                throw new RemoteError(ExitCodes.Refused, $"There's already a project called {name}.");
            return RemoteReply.Ok(ProjectInfo(p));
        }

        private JsonObject ProjectAutoStart(JsonObject req)
        {
            var (p, added) = Find(req);
            var on = req["on"].ReadBool() ?? true;
            OnUi(() => p.AutoStart = on);
            return Reply(ProjectInfo(p), added);
        }

        private JsonObject Fold(JsonObject req)
        {
            var (p, added) = Find(req);
            var name = req["section"].ReadString() ?? "";
            var folded = req["folded"].ReadBool() ?? true;
            OnUi(() =>
            {
                var section = p.Sections.FirstOrDefault(s => s.ShowHeader && (s.Name.Equals(name, StringComparison.OrdinalIgnoreCase)
                                                                              || !s.IsNamed && name.Equals(Targets.OtherSection, StringComparison.OrdinalIgnoreCase)))
                              ?? throw new RemoteError(ExitCodes.NotFound, Targets.NotFoundMessage(Runner(p).Project, name, sectionsOnly: true));
                section.IsExpanded = !folded;
                return true;
            });
            return Reply(new JsonObject(), added);
        }

        // a config file path or a project name. a config file not in the list yet is added,
        // unless the command only makes sense for added ones or an AI may only read
        private (ProjectViewModel Project, bool Added) Find(JsonObject req, bool autoAdd = true)
        {
            var key = req["project"].ReadString() ?? throw new RemoteError(ExitCodes.Usage, "No project given.");
            return OnUi(() =>
            {
                if (req["via"].ReadString() == "ai" && AiAccess.Level(_vm.Settings.AiAccess) != AiAccess.Full)
                    autoAdd = false;
                var entry = _vm.Settings.Find(key);
                if (entry != null && _vm.Projects.FirstOrDefault(p => p.Entry == entry) is { } found)
                    return (found, false);
                if (autoAdd && File.Exists(key))
                {
                    try
                    {
                        return (_vm.AddProjectFile(key, null), true);
                    }
                    catch (InvalidOperationException e)
                    {
                        throw new RemoteError(ExitCodes.Refused, $"{key} isn't in Dev Runner yet, and it can't be added: {e.Message} "
                                                                 + "Use --project <name> for the one Dev Runner has, or devrunner project add --name <new name> to add this one too.");
                    }
                }
                var names = string.Join(", ", _vm.Projects.Select(p => p.Name));
                throw new RemoteError(ExitCodes.NotFound, $"Dev Runner has no project '{key}'." + (names.Length > 0 ? $" Projects: {names}." : ""));
            });
        }

        private static ProjectRunner Runner(ProjectViewModel p)
        {
            return p.Runner ?? throw new RemoteError(ExitCodes.Failed, $"{p.Name} can't be loaded: {p.Error}");
        }

        private static List<ServiceRunner> Picked(JsonObject req, ProjectRunner r)
        {
            // by key: a reload gives the project new config objects
            var keys = Targets.Resolve(r.Project, Words(req["targets"]), Words(req["sections"])).Select(c => c.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
            return r.Services.Where(s => keys.Contains(s.Key)).ToList();
        }

        private static List<string> Words(JsonNode? list)
        {
            return (list as JsonArray)?.Select(t => t.ReadString()).OfType<string>().ToList() ?? [];
        }

        private static JsonArray Keys(IEnumerable<ServiceRunner> services)
        {
            return new JsonArray(services.Select(s => (JsonNode?)s.Key).ToArray());
        }

        private static JsonObject Reply(JsonObject data, bool added)
        {
            if (added)
                data["added"] = true;
            return RemoteReply.Ok(data);
        }

        private static JsonObject ProjectInfo(ProjectViewModel p)
        {
            var r = p.Runner;
            return new JsonObject
            {
                ["name"] = p.Name,
                ["config"] = p.ConfigPath,
                ["active"] = r?.SessionActive == true,
                ["running"] = r?.Services.Count(s => s.State == ServiceState.Running) ?? 0,
                ["total"] = r?.Services.Count ?? 0,
                ["memory"] = r?.TotalWorkingSet ?? 0,
                ["managed"] = r?.IsManaged == true,
                ["building"] = r?.IsBuilding == true,
                ["startTimeoutSec"] = r?.Project.Config.Globals.StartTimeoutSec ?? 90,
                ["autoStart"] = p.AutoStart,
                ["error"] = p.Error,
            };
        }

        private static JsonObject ServiceInfo(ProjectRunner r, ServiceRunner s)
        {
            return new JsonObject
            {
                ["key"] = s.Key,
                ["name"] = s.Name,
                ["section"] = s.Config.GroupName,
                ["type"] = s.Config.Kind.ToString().ToLowerInvariant(),
                ["state"] = s.State.ToString().ToLowerInvariant(),
                ["notResponding"] = s.NotResponding,
                ["problem"] = s.LastProblem,
                ["enabled"] = r.IsEnabled(s),
                ["port"] = r.PortOf(s),
                ["url"] = r.UrlOf(s),
                ["memory"] = s.Metrics.WorkingSet,
                ["cpu"] = Math.Round(s.Metrics.CpuPercent, 1),
                ["pid"] = s.Pid,
                ["container"] = s.Container,
                ["startedAt"] = s.StartedAt,
                ["lastSeq"] = s.Logs.LastSeq,
            };
        }

        private T OnUi<T>(Func<T> work)
        {
            return _ui.Invoke(work);
        }
    }
}
