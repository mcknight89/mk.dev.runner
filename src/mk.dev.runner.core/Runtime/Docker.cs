using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace mk.dev.runner.core.Runtime
{
    // Short docker CLI calls: is the engine up, stop or remove a container, read container stats.
    internal static partial class Docker
    {
        public static readonly string[] ComposeFileNames = ["compose.yaml", "compose.yml", "docker-compose.yml", "docker-compose.yaml"];

        public sealed record Result(int Code, string Output, string Error, bool Started = true)
        {
            public bool Ok => Code == 0;
        }

        public static Result Run(IEnumerable<string> args, string? dir = null, int timeoutMs = 15000)
        {
            var psi = new ProcessStartInfo("docker")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };
            if (dir != null)
                psi.WorkingDirectory = dir;
            foreach (var a in args)
                psi.ArgumentList.Add(a);
            try
            {
                using var p = Process.Start(psi)!;
                var output = p.StandardOutput.ReadToEndAsync();
                var error = p.StandardError.ReadToEndAsync();
                if (!p.WaitForExit(timeoutMs))
                {
                    try
                    {
                        p.Kill(entireProcessTree: true);
                    }
                    catch { }
                    return new Result(-1, "", "docker didn't answer in time");
                }
                return new Result(p.ExitCode, output.Result.Trim(), error.Result.Trim());
            }
            catch (Exception e)
            {
                return new Result(-1, "", e.Message, Started: false);
            }
        }

        // Null when Docker is ready, otherwise what to tell the user.
        public static string? NotReady()
        {
            var r = Run(["info", "--format", "{{.ServerVersion}}"], timeoutMs: 10000);
            if (r.Ok && r.Output.Length > 0)
                return null;
            if (!r.Started)
                return "Docker isn't installed (or isn't on the PATH)";
            return "Docker isn't running. Start Docker Desktop";
        }

        public static string? FindComposeFile(string dir, string? file)
        {
            if (!string.IsNullOrWhiteSpace(file))
            {
                var path = Path.GetFullPath(Path.Combine(dir, file.Trim()));
                return File.Exists(path) ? path : null;
            }
            return ComposeFileNames.Select(n => Path.Combine(dir, n)).FirstOrDefault(File.Exists);
        }

        // A valid container name: lower case letters, digits and - _ . only.
        public static string ContainerName(string text)
        {
            return "devrunner-" + SafeName().Replace(text.ToLowerInvariant(), "-").Trim('-', '.', '_');
        }

        public sealed record Stats(long Memory, double Cpu);

        // Every running container's memory and CPU, by both name and id.
        public static Dictionary<string, Stats> AllStats()
        {
            var r = Run(["stats", "--no-stream", "--format", "{{.ID}}\t{{.Name}}\t{{.MemUsage}}\t{{.CPUPerc}}"], timeoutMs: 20000);
            var all = new Dictionary<string, Stats>(StringComparer.OrdinalIgnoreCase);
            if (!r.Ok)
                return all;
            foreach (var line in r.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var parts = line.Split('\t');
                if (parts.Length < 4)
                    continue;
                var mem = ParseBytes(parts[2].Split('/')[0]);
                var cpu = double.TryParse(parts[3].TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out var c) ? c : 0;
                var stats = new Stats(mem, cpu);
                all[parts[0]] = stats;
                all[parts[1]] = stats;
            }
            return all;
        }

        public static long ParseBytes(string text)
        {
            var m = SizeText().Match(text.Trim());
            if (!m.Success || !double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var n))
                return 0;
            var unit = m.Groups[2].Value.ToUpperInvariant();
            double scale = unit switch
            {
                "KIB" => 1024,
                "MIB" => 1024d * 1024,
                "GIB" => 1024d * 1024 * 1024,
                "TIB" => 1024d * 1024 * 1024 * 1024,
                "KB" => 1000,
                "MB" => 1000d * 1000,
                "GB" => 1000d * 1000 * 1000,
                "TB" => 1000d * 1000 * 1000 * 1000,
                _ => 1,
            };
            return (long)(n * scale);
        }

        [GeneratedRegex(@"^([\d.]+)\s*([a-zA-Z]*)$")]
        private static partial Regex SizeText();

        [GeneratedRegex(@"[^a-z0-9_.-]+")]
        private static partial Regex SafeName();
    }
}
