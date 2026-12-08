using System.Text.Json.Nodes;
using mk.dev.runner.core.Remote;
using mk.helpers;

namespace mk.dev.runner.cli
{
    // The projects Dev Runner shows. These all go through the app, which owns its settings.
    internal static class Projects
    {
        public static readonly string[] Subs = ["add", "remove", "rename", "autostart"];

        public static int List(CliArgs a)
        {
            a.Allow("projects");
            a.NoMoreWords("projects");
            var reply = AppLink.Send(new JsonObject { ["cmd"] = "projects" });
            if (Output.Json)
            {
                Output.WriteReply(reply);
                return ExitCodes.Ok;
            }
            var list = (reply["projects"] as JsonArray ?? []).OfType<JsonObject>().ToList();
            if (list.Count == 0)
            {
                Output.Line("No projects yet. Add one with devrunner init or devrunner project add.");
                return ExitCodes.Ok;
            }
            var width = list.Max(p => p["name"].ReadString()?.Length ?? 0);
            foreach (var p in list)
            {
                var state = p["error"].ReadString() is { } error ? Output.Bad("can't load: " + error)
                    : p["active"].ReadBool() == true ? Output.Good($"{p["running"].ReadInt()}/{p["total"].ReadInt()} running")
                    : Output.Dim($"stopped, {p["total"].ReadInt()} services");
                var auto = p["autoStart"].ReadBool() == true ? Output.Dim("  autostart") : "";
                Output.Line($"{(p["name"].ReadString() ?? "").PadRight(width)}  {state}{auto}");
                Output.Line($"{"".PadRight(width)}  {Output.Dim(p["config"].ReadString() ?? "")}");
            }
            return ExitCodes.Ok;
        }

        public static int Run(CliArgs a)
        {
            return Commands.Sub(a, "project", Subs) switch
            {
                "add" => Add(a),
                "remove" => Remove(a),
                "rename" => Rename(a),
                _ => AutoStart(a),
            };
        }

        private static int Add(CliArgs a)
        {
            a.Allow("project add", "name");
            var folder = a.Next() ?? Environment.CurrentDirectory;
            a.NoMoreWords("project add");
            var config = ProjectRef.ConfigIn(Path.GetFullPath(folder));
            var reply = AppLink.Send(new JsonObject { ["cmd"] = "project-add", ["path"] = config, ["name"] = a.Value("name") });
            return Done(reply, $"Added {reply["name"].ReadString()} to Dev Runner.");
        }

        private static int Remove(CliArgs a)
        {
            a.Allow("project remove", "yes");
            a.NoMoreWords("project remove");
            var project = ProjectRef.Resolve(a);
            Output.Confirm(a, "Take this project out of Dev Runner? Its files stay.");
            var reply = AppLink.Send(new JsonObject { ["cmd"] = "project-remove", ["project"] = project });
            return Done(reply, $"Removed {reply["name"].ReadString()} from Dev Runner. Its files are still there.");
        }

        private static int Rename(CliArgs a)
        {
            a.Allow("project rename");
            var name = a.Need("the new name");
            a.NoMoreWords("project rename");
            var reply = AppLink.Send(new JsonObject { ["cmd"] = "project-rename", ["project"] = ProjectRef.Resolve(a), ["name"] = name });
            return Done(reply, $"Renamed to {reply["name"].ReadString()}.");
        }

        private static int AutoStart(CliArgs a)
        {
            a.Allow("project autostart");
            var word = a.Need("on or off");
            a.NoMoreWords("project autostart");
            if (word is not ("on" or "off"))
                throw new RemoteError(ExitCodes.Usage, "Use on or off.");
            var project = ProjectRef.Resolve(a);
            var reply = ProjectRef.Send(new JsonObject { ["cmd"] = "project-autostart", ["project"] = project, ["on"] = word == "on" });
            return Done(reply, word == "on" ? $"{reply["name"].ReadString()} starts when Dev Runner opens." : $"{reply["name"].ReadString()} no longer starts on its own.");
        }

        private static int Done(JsonObject reply, string text)
        {
            if (Output.Json)
                Output.WriteReply(reply);
            else
                Output.Line(text);
            return ExitCodes.Ok;
        }
    }
}
