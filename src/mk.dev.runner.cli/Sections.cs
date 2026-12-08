using System.Text.Json.Nodes;
using mk.dev.runner.core;
using mk.dev.runner.core.Remote;

namespace mk.dev.runner.cli
{
    // section list|add|rename|move|remove|fold|unfold
    internal static class Sections
    {
        public static readonly string[] Subs = ["list", "add", "rename", "move", "remove", "fold", "unfold"];

        public static int Run(CliArgs a)
        {
            return Commands.Sub(a, "section", Subs) switch
            {
                "list" => List(a),
                "add" => Add(a),
                "rename" => Rename(a),
                "move" => Move(a),
                "remove" => Remove(a),
                var fold => Fold(a, fold == "fold"),
            };
        }

        private static int List(CliArgs a)
        {
            a.Allow("section list");
            a.NoMoreWords("section list");
            var p = ProjectRef.Load(a);
            var names = p.SectionNames();
            var groups = names.Select(n => (Name: n, Keys: Keys(p, n))).ToList();
            var other = Keys(p, "");
            if (other.Count > 0 || names.Count == 0)
                groups.Add((Targets.OtherSection, other));
            if (Output.Json)
            {
                Output.Write(new JsonArray(groups.Select(g => (JsonNode)new JsonObject
                {
                    ["name"] = g.Name,
                    ["services"] = new JsonArray(g.Keys.Select(k => (JsonNode?)k).ToArray()),
                }).ToArray()));
                return ExitCodes.Ok;
            }
            if (names.Count == 0)
                Output.Line(Output.Dim("No sections: the services show as one list. Add one with devrunner section add <name>."));
            foreach (var (name, keys) in groups)
                Output.Line($"{Output.Bold(name)}  {Output.Dim(keys.Count == 0 ? "(empty)" : string.Join(", ", keys))}");
            return ExitCodes.Ok;
        }

        private static int Add(CliArgs a)
        {
            a.Allow("section add", "before", "after", "dry-run", "force");
            var name = a.Need("the section's name").Trim();
            a.NoMoreWords("section add");
            var p = ProjectRef.Load(a);
            if (Existing(p, name) != null || name.Equals(Targets.OtherSection, StringComparison.OrdinalIgnoreCase))
                throw new RemoteError(ExitCodes.Refused, $"There's already a section called {name}.");
            return Edits.Apply(a, p, $"Added the {name} section.", project =>
            {
                var names = project.SectionNames();
                names.Insert(Position(a, project, names) ?? names.Count, name);
                project.SaveLayout(names, Layout(project));
            });
        }

        private static int Rename(CliArgs a)
        {
            a.Allow("section rename", "dry-run", "force");
            var p = ProjectRef.Load(a);
            var old = Need(p, a.Need("the section"));
            var name = a.Need("the new name").Trim();
            a.NoMoreWords("section rename");
            if (Existing(p, name) is { } taken && taken != old)
                throw new RemoteError(ExitCodes.Refused, $"There's already a section called {name}.");
            return Edits.Apply(a, p, $"Renamed {old} to {name}.", project =>
            {
                var names = project.SectionNames().Select(n => Same(n, old) ? name : n).ToList();
                project.SaveLayout(names, Layout(project).Select(x => (x.Key, Same(x.Group, old) ? name : x.Group)).ToList());
            });
        }

        private static int Move(CliArgs a)
        {
            a.Allow("section move", "before", "after", "dry-run", "force");
            var p = ProjectRef.Load(a);
            var name = Need(p, a.Need("the section"));
            a.NoMoreWords("section move");
            if (!a.Has("before") && !a.Has("after"))
                throw new RemoteError(ExitCodes.Usage, "Say where: --before <section> or --after <section>.");
            return Edits.Apply(a, p, $"Moved {name}.", project =>
            {
                var names = project.SectionNames();
                names.Remove(name);
                names.Insert(Position(a, project, names)!.Value, name);
                var layout = Layout(project);
                var ordered = names.SelectMany(n => layout.Where(x => Same(x.Group, n))).Concat(layout.Where(x => x.Group.Length == 0)).ToList();
                project.SaveLayout(names, ordered);
            });
        }

        private static int Remove(CliArgs a)
        {
            a.Allow("section remove", "yes", "dry-run", "force");
            var p = ProjectRef.Load(a);
            var name = Need(p, a.Need("the section"));
            a.NoMoreWords("section remove");
            var count = Keys(p, name).Count;
            if (count > 0 && !a.Has("dry-run"))
                Output.Confirm(a, $"Remove the {name} section? Its {count} service{(count == 1 ? "" : "s")} move to Other.");
            return Edits.Apply(a, p, $"Removed the {name} section.", project =>
                project.SaveLayout(project.SectionNames().Where(n => !Same(n, name)).ToList(),
                                   Layout(project).Select(x => (x.Key, Same(x.Group, name) ? "" : x.Group)).ToList()));
        }

        private static int Fold(CliArgs a, bool fold)
        {
            a.Allow(fold ? "section fold" : "section unfold");
            var name = a.Need("the section");
            a.NoMoreWords("section fold");
            var request = ProjectRef.Request("fold", a);
            request["section"] = name;
            request["folded"] = fold;
            ProjectRef.Send(request);
            if (Output.Json)
                Output.Write(new JsonObject());
            return ExitCodes.Ok;
        }

        // The section's name as the project spells it, or null.
        public static string? Existing(Project p, string word)
        {
            return p.SectionNames().FirstOrDefault(n => n.Equals(word.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        private static string Need(Project p, string word)
        {
            return Existing(p, word) ?? throw new RemoteError(ExitCodes.NotFound, Targets.NotFoundMessage(p, word, sectionsOnly: true));
        }

        private static int? Position(CliArgs a, Project p, List<string> names)
        {
            var word = a.Value("before") ?? a.Value("after");
            if (word == null)
                return null;
            var anchor = Need(p, word);
            var at = names.IndexOf(anchor);
            return a.Has("after") ? at + 1 : at;
        }

        private static List<string> Keys(Project p, string section)
        {
            return p.Config.Services.Where(s => s.GroupName.Equals(section, StringComparison.OrdinalIgnoreCase)).Select(s => s.Key).ToList();
        }

        private static bool Same(string a, string b)
        {
            return a.Equals(b, StringComparison.OrdinalIgnoreCase);
        }

        private static List<(string Key, string Group)> Layout(Project p)
        {
            return p.Config.Services.Select(s => (s.Key, s.GroupName)).ToList();
        }
    }
}
