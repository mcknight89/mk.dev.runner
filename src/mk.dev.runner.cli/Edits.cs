using System.Text.Json.Nodes;
using mk.dev.runner.core;
using mk.dev.runner.core.Remote;

namespace mk.dev.runner.cli
{
    // Changes to a project's files: checked like the editor checks them, shown without saving with --dry-run,
    // and applied in Dev Runner straight away when it has the project open.
    internal static class Edits
    {
        public static int Apply(CliArgs a, Project project, string done, Action<Project> change, string notify = "reload", bool touchesConfig = true)
        {
            if (touchesConfig)
                CheckComments(a, project);
            if (a.Has("dry-run"))
                return DryRun(project, change);
            try
            {
                change(project);
            }
            catch (InvalidOperationException e)
            {
                throw new RemoteError(ExitCodes.Refused, "Not saved: " + e.Message);
            }
            if (Output.Json)
                Output.Write(new JsonObject { ["done"] = done });
            else
                Output.Line(done);
            if (AppLink.Notify(notify, project.ConfigPath) is { } problem)
            {
                Output.Note($"Saved, but Dev Runner couldn't apply it: {problem}");
                return ExitCodes.Failed;
            }
            return ExitCodes.Ok;
        }

        public static void CheckComments(CliArgs a, Project project)
        {
            if (project.ConfigHasComments && !a.Has("force"))
                throw new RemoteError(ExitCodes.Refused, $"{Path.GetFileName(project.ConfigPath)} has comments, and saving it would drop them. Add --force to save anyway.");
        }

        // Makes the change on a copy of the files and shows the difference.
        private static int DryRun(Project project, Action<Project> change)
        {
            var dir = Directory.CreateTempSubdirectory("devrunner-");
            try
            {
                var config = Path.Combine(dir.FullName, Path.GetFileName(project.ConfigPath));
                var local = Path.Combine(dir.FullName, Path.GetRelativePath(project.ConfigDir, project.LocalPath));
                File.Copy(project.ConfigPath, config);
                if (File.Exists(project.LocalPath))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(local)!);
                    File.Copy(project.LocalPath, local);
                }
                try
                {
                    change(Project.Load(config));
                }
                catch (InvalidOperationException e)
                {
                    throw new RemoteError(ExitCodes.Refused, "Not valid: " + e.Message);
                }
                var changed = ShowDiff(project.ConfigPath, config) | ShowDiff(project.LocalPath, local);
                if (!changed)
                    Output.Line("No change.");
                Output.Note(Output.Dim("Dry run: nothing was saved."));
                return ExitCodes.Ok;
            }
            finally
            {
                try
                {
                    dir.Delete(recursive: true);
                }
                catch (IOException) { }
            }
        }

        private static bool ShowDiff(string beforePath, string afterPath)
        {
            var before = File.Exists(beforePath) ? File.ReadAllLines(beforePath) : [];
            var after = File.Exists(afterPath) ? File.ReadAllLines(afterPath) : [];
            if (before.SequenceEqual(after))
                return false;
            Output.Line(Output.Bold(beforePath));
            var ops = Diff(before, after);
            var near = new bool[ops.Count];
            for (var i = 0; i < ops.Count; i++)
                if (ops[i].Kind != ' ')
                    for (var j = Math.Max(0, i - 2); j <= Math.Min(ops.Count - 1, i + 2); j++)
                        near[j] = true;
            var gap = false;
            for (var i = 0; i < ops.Count; i++)
            {
                if (!near[i])
                {
                    gap = true;
                    continue;
                }
                if (gap)
                    Output.Line(Output.Dim("  …"));
                gap = false;
                var (kind, text) = ops[i];
                Output.Line(kind switch
                {
                    '-' => Output.Bad("- " + text),
                    '+' => Output.Good("+ " + text),
                    _ => "  " + text,
                });
            }
            return true;
        }

        // Line by line difference (longest common subsequence); config files are small.
        private static List<(char Kind, string Text)> Diff(string[] a, string[] b)
        {
            var lcs = new int[a.Length + 1, b.Length + 1];
            for (var i = a.Length - 1; i >= 0; i--)
                for (var j = b.Length - 1; j >= 0; j--)
                    lcs[i, j] = a[i] == b[j] ? lcs[i + 1, j + 1] + 1 : Math.Max(lcs[i + 1, j], lcs[i, j + 1]);
            var ops = new List<(char, string)>();
            var x = 0;
            var y = 0;
            while (x < a.Length || y < b.Length)
            {
                if (x < a.Length && y < b.Length && a[x] == b[y])
                {
                    ops.Add((' ', a[x++]));
                    y++;
                }
                else if (x < a.Length && (y == b.Length || lcs[x + 1, y] >= lcs[x, y + 1]))
                    ops.Add(('-', a[x++]));
                else
                    ops.Add(('+', b[y++]));
            }
            return ops;
        }
    }
}
