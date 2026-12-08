using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using mk.dev.runner.core;
using mk.dev.runner.core.Logs;
using mk.dev.runner.core.Remote;
using mk.helpers;

namespace mk.dev.runner.cli
{
    // logs and runs
    internal static class Logs
    {
        private sealed record Line(string Service, DateTime Time, string Text);

        public static int Show(CliArgs a)
        {
            a.Allow("logs", "lines", "errors", "since", "until", "grep", "follow", "run", "no-time", "section");
            var since = When(a.Value("since"), "since");
            var until = When(a.Value("until"), "until");
            var grep = a.Value("grep") is { } g ? Pattern(g) : null;
            var keep = a.Int("lines") ?? 50;
            bool Wanted(Line l)
            {
                return (!a.Has("errors") || LogFilter.IsError(l.Text))
                       && (since == null || l.Time >= since) && (until == null || l.Time <= until)
                       && (grep == null || grep.IsMatch(l.Text.StripAnsi()));
            }

            if (a.Value("run") is { } run)
            {
                var old = FromFile(a, run).Where(Wanted).ToList();
                Print(keep > 0 ? old.TakeLast(keep) : old, a, showService: false);
                return ExitCodes.Ok;
            }

            var request = ProjectRef.Request("logs", a);
            var services = Everyday.ServiceList(ProjectRef.Send(request));
            var several = services.Count > 1;
            var after = new JsonObject();
            var lines = Collect(services, after).Where(Wanted).ToList();
            Print(keep > 0 ? lines.TakeLast(keep) : lines, a, several);
            if (!a.Has("follow"))
                return ExitCodes.Ok;

            request["after"] = after;
            while (true)
            {
                Thread.Sleep(500);
                services = Everyday.ServiceList(AppLink.TrySend(request)
                                             ?? throw new RemoteError(ExitCodes.NoApp, "Dev Runner closed."));
                if (services.Any(s => s["reset"].ReadBool() == true))
                    Output.Note(Output.Dim("… some lines were skipped (the log moved on faster than it was read)"));
                Print(Collect(services, after).Where(Wanted), a, several);
            }
        }

        // Every service's new lines in time order; remembers the last line seen for next time.
        private static List<Line> Collect(List<JsonObject> services, JsonObject after)
        {
            var all = new List<Line>();
            foreach (var s in services)
            {
                var name = Everyday.Name(s);
                after[s["key"].ReadString()!] = s["lastSeq"]?.DeepClone();
                foreach (var l in (s["lines"] as JsonArray)?.OfType<JsonObject>() ?? [])
                    all.Add(new Line(name, l["time"]!.GetValue<DateTime>(), l["text"].ReadString() ?? ""));
            }
            return all.OrderBy(l => l.Time).ToList();
        }

        private static void Print(IEnumerable<Line> lines, CliArgs a, bool showService)
        {
            foreach (var l in lines)
            {
                if (Output.Json)
                {
                    Console.Out.WriteLine(new JsonObject { ["service"] = l.Service, ["time"] = l.Time, ["text"] = l.Text.StripAnsi() }.ToJsonString(Output.OneLine));
                    continue;
                }
                var time = a.Has("no-time") ? "" : Output.Dim(l.Time.ToString("HH:mm:ss", CultureInfo.InvariantCulture)) + " ";
                var who = showService ? Output.Info(l.Service) + " " : "";
                Output.Line(time + who + l.Text);
            }
            Console.Out.Flush();
        }

        // Lines from an earlier run's log file: "previous", or a number from devrunner runs (1 is the current run).
        private static IEnumerable<Line> FromFile(CliArgs a, string which)
        {
            var (name, runs) = RunList(a);
            var n = which.Equals("previous", StringComparison.OrdinalIgnoreCase) ? 2
                : int.TryParse(which, out var i) && i > 0 ? i
                : throw new RemoteError(ExitCodes.Usage, "--run takes previous or a run number from devrunner runs.");
            if (n > runs.Count)
                throw new RemoteError(ExitCodes.NotFound, $"{name} has {runs.Count} run{(runs.Count == 1 ? "" : "s")} on record.");
            var run = runs[n - 1];
            var day = run["started"]!.GetValue<DateTime>().Date;
            var last = TimeSpan.Zero;
            foreach (var text in File.ReadLines(run["path"].ReadString()!))
            {
                if (text.StartsWith("# ") || text.Length < 13 || !TimeSpan.TryParseExact(text[..12], @"hh\:mm\:ss\.fff", CultureInfo.InvariantCulture, out var t))
                    continue;
                if (t < last)
                    day = day.AddDays(1);
                last = t;
                yield return new Line(name, day + t, text[13..]);
            }
        }

        public static int Runs(CliArgs a)
        {
            a.Allow("runs");
            var (name, runs) = RunList(a);
            if (Output.Json)
            {
                Output.Write(new JsonArray(runs.Select(r => r.DeepClone()).ToArray()));
                return ExitCodes.Ok;
            }
            if (runs.Count == 0)
                Output.Line($"{name} has no runs on record.");
            for (var i = 0; i < runs.Count; i++)
            {
                var r = runs[i];
                var started = r["started"]!.GetValue<DateTime>();
                var how = r["current"].ReadBool() == true ? Output.Good("current run")
                    : Format.Duration(File.GetLastWriteTime(r["path"].ReadString()!) - started) + (r["crashed"].ReadBool() == true ? " · " + Output.Bad("crashed") : "");
                Output.Line($"{i + 1,3}  {started:ddd d MMM HH:mm}  {how}");
            }
            return ExitCodes.Ok;
        }

        private static (string Name, List<JsonObject> Runs) RunList(CliArgs a)
        {
            if (a.Words.Count != 1)
                throw new RemoteError(ExitCodes.Usage, "Name one service, e.g. devrunner runs api.");
            var reply = ProjectRef.Send(ProjectRef.Request("runs", a));
            return (reply["name"].ReadString()!, (reply["runs"] as JsonArray)?.OfType<JsonObject>().ToList() ?? []);
        }

        // The error lines of a service's current log, or its last lines when none look like errors.
        public static List<string> ErrorLines(string project, string key, int count = 12)
        {
            var reply = AppLink.TrySend(ProjectRef.Request("logs", project, [key]));
            var lines = Collect(reply == null ? [] : Everyday.ServiceList(reply), new JsonObject()).Select(l => l.Text).ToList();
            var errors = lines.Where(LogFilter.IsError).ToList();
            return (errors.Count > 0 ? errors : lines).TakeLast(count).ToList();
        }

        // 5m, 30s, 2h, 1d, or a time (14:30) or date and time.
        private static DateTime? When(string? text, string option)
        {
            if (text == null)
                return null;
            var m = Regex.Match(text.Trim(), @"^(\d+)\s*(s|m|h|d)$", RegexOptions.IgnoreCase);
            if (m.Success)
            {
                var n = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                return DateTime.Now - m.Groups[2].Value.ToLowerInvariant() switch
                {
                    "s" => TimeSpan.FromSeconds(n),
                    "m" => TimeSpan.FromMinutes(n),
                    "h" => TimeSpan.FromHours(n),
                    _ => TimeSpan.FromDays(n),
                };
            }
            if (TimeSpan.TryParse(text, CultureInfo.InvariantCulture, out var t) && text.Contains(':'))
                return DateTime.Today + t;
            if (DateTime.TryParse(text, CultureInfo.CurrentCulture, DateTimeStyles.AssumeLocal, out var at))
                return at;
            throw new RemoteError(ExitCodes.Usage, $"--{option} takes a length like 5m, 2h or 1d, or a time like 14:30.");
        }

        private static Regex Pattern(string text)
        {
            try
            {
                return new Regex(text, RegexOptions.IgnoreCase);
            }
            catch (ArgumentException e)
            {
                throw new RemoteError(ExitCodes.Usage, $"--grep isn't a valid pattern: {e.Message}");
            }
        }
    }
}
