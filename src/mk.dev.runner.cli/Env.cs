using System.Text.Json.Nodes;
using mk.dev.runner.core;
using mk.dev.runner.core.Remote;

namespace mk.dev.runner.cli
{
    // Variables in .dev.json (shared), or --private ones in the local file on this machine only.
    internal static class Env
    {
        public static readonly string[] Subs = ["list", "set", "unset"];

        public static int Run(CliArgs a)
        {
            return Commands.Sub(a, "env", Subs) switch
            {
                "list" => List(a),
                "set" => Set(a),
                _ => Unset(a),
            };
        }

        private static int List(CliArgs a)
        {
            a.Allow("env list", "service", "show-values");
            a.NoMoreWords("env list");
            var p = ProjectRef.Load(a);
            var key = ServiceKey(a, p);
            var shared = p.GetEnv(key, EnvScope.Shared);
            var mine = p.GetEnv(key, EnvScope.Local);
            var show = a.Has("show-values");
            if (show && !Output.IsTerminal)
                throw new RemoteError(ExitCodes.Refused, "--show-values only works in a terminal, so private values don't end up in a file or a log.");
            if (Output.Json)
            {
                Output.Write(new JsonObject
                {
                    ["shared"] = Map(shared, hide: false),
                    ["private"] = Map(mine, hide: !show),
                });
                return ExitCodes.Ok;
            }
            if (shared.Count + mine.Count == 0)
            {
                Output.Line(key == null ? "No project variables." : $"No variables for {key}.");
                return ExitCodes.Ok;
            }
            foreach (var (k, v) in shared.OrderBy(x => x.Key, StringComparer.OrdinalIgnoreCase))
                Output.Line($"{k}={v}");
            foreach (var (k, v) in mine.OrderBy(x => x.Key, StringComparer.OrdinalIgnoreCase))
                Output.Line($"{k}={(show ? v : "••••")}  {Output.Dim("private")}");
            return ExitCodes.Ok;
        }

        private static int Set(CliArgs a)
        {
            a.Allow("env set", "service", "private", "dry-run", "force");
            if (a.Words.Count == 0)
                throw new RemoteError(ExitCodes.Usage, "Give at least one K=V.");
            var pairs = Pairs(a.Words).ToList();
            var p = ProjectRef.Load(a);
            var key = ServiceKey(a, p);
            var scope = a.Has("private") ? EnvScope.Local : EnvScope.Shared;
            var done = $"Set {string.Join(", ", pairs.Select(x => x.Key))}" + Where(key, scope);
            return Edits.Apply(a, p, done, project =>
            {
                var env = project.GetEnv(key, scope);
                foreach (var (k, v) in pairs)
                    env[k] = v;
                project.SetEnv(key, scope, env);
            }, notify: "env-changed", touchesConfig: scope == EnvScope.Shared);
        }

        private static int Unset(CliArgs a)
        {
            a.Allow("env unset", "service", "private", "dry-run", "force");
            if (a.Words.Count == 0)
                throw new RemoteError(ExitCodes.Usage, "Give at least one variable name.");
            var names = a.Words.ToList();
            var p = ProjectRef.Load(a);
            var key = ServiceKey(a, p);
            var scope = a.Has("private") ? EnvScope.Local : EnvScope.Shared;
            var env = p.GetEnv(key, scope);
            var missing = names.Where(n => !env.ContainsKey(n)).ToList();
            if (missing.Count > 0)
                throw new RemoteError(ExitCodes.NotFound, $"Not set{Where(key, scope)}: {string.Join(", ", missing)}.");
            var done = $"Removed {string.Join(", ", names)}" + Where(key, scope);
            return Edits.Apply(a, p, done, project =>
            {
                var current = project.GetEnv(key, scope);
                foreach (var n in names)
                    current.Remove(n);
                project.SetEnv(key, scope, current);
            }, notify: "env-changed", touchesConfig: scope == EnvScope.Shared);
        }

        // K=V words. The value can be empty and can contain '='.
        public static IEnumerable<KeyValuePair<string, string>> Pairs(IEnumerable<string> words)
        {
            foreach (var w in words)
            {
                var eq = w.IndexOf('=');
                if (eq <= 0)
                    throw new RemoteError(ExitCodes.Usage, $"'{w}' isn't K=V.");
                yield return new KeyValuePair<string, string>(w[..eq].Trim(), w[(eq + 1)..]);
            }
        }

        private static string? ServiceKey(CliArgs a, Project p)
        {
            var word = a.Value("service");
            return word == null ? null : Services.Find(p, word).Key;
        }

        private static string Where(string? key, EnvScope scope)
        {
            var who = key == null ? "" : $" for {key}";
            return scope == EnvScope.Local ? who + " on this machine." : who + ".";
        }

        private static JsonObject Map(Dictionary<string, string> env, bool hide)
        {
            var o = new JsonObject();
            foreach (var (k, v) in env.OrderBy(x => x.Key, StringComparer.OrdinalIgnoreCase))
                o[k] = hide ? null : v;
            return o;
        }
    }
}
