using System.Diagnostics;
using System.Text;

namespace mk.dev.runner.core.Runtime
{
    // Runs a short command line tool and collects what it printed.
    internal static class ShortProcess
    {
        public sealed record Result(int Code, string Output, string Error, bool Started = true)
        {
            public bool Ok => Code == 0;
        }

        public static Result Run(string exe, IEnumerable<string> args, string? dir = null, int timeoutMs = 15000)
        {
            var psi = new ProcessStartInfo(exe)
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
                    return new Result(-1, "", $"{exe} didn't answer in time");
                }
                return new Result(p.ExitCode, output.Result.Trim(), error.Result.Trim());
            }
            catch (Exception e)
            {
                return new Result(-1, "", e.Message, Started: false);
            }
        }
    }
}
