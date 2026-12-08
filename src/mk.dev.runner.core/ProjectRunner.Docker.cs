using mk.dev.runner.core.Config;
using mk.dev.runner.core.Native;
using mk.dev.runner.core.Runtime;

namespace mk.dev.runner.core
{
    // docker and compose services. The attached `docker run` / `docker compose up` is the service's process, so its
    // output is the log; stopping also stops the container, because killing the docker client alone leaves it running.
    public sealed partial class ProjectRunner
    {
        private Dictionary<string, Docker.Stats> _dockerStats = new(StringComparer.OrdinalIgnoreCase);
        private DateTime _dockerStatsAt = DateTime.MinValue;
        private int _dockerStatsBusy;

        private string ContainerName(ServiceConfig c)
        {
            return Docker.ContainerName($"{Project.Name}-{c.Key}-{Project.LockKey[..Math.Min(6, Project.LockKey.Length)]}");
        }

        // Runs before a container service starts. Returns why it can't, or null.
        private string? PrepareContainer(ServiceRunner s, string dir)
        {
            var c = s.Config;
            if (Docker.NotReady() is { } why)
                return why;
            if (c.IsDocker)
            {
                if (string.IsNullOrWhiteSpace(c.Image))
                    return "no image to run";
                var name = ContainerName(c);
                s.Container = name;
                // A container left behind (Dev Runner closed without stopping it) would block the name and the port.
                Docker.Run(["rm", "-f", name]);
                return null;
            }
            if (Docker.FindComposeFile(dir, c.ComposeFile) is not { } file)
                return string.IsNullOrWhiteSpace(c.ComposeFile)
                    ? $"no compose file in {dir} (looked for {string.Join(", ", Docker.ComposeFileNames)})"
                    : $"compose file not found: {c.ComposeFile}";
            s.ComposeFilePath = file;
            s.Container = null;
            return null;
        }

        private List<string> ContainerArgs(ServiceRunner s, int? port, IEnumerable<string> envKeys)
        {
            var c = s.Config;
            if (c.IsCompose)
                return ["docker", "compose", "-f", s.ComposeFilePath!, "up", c.ComposeServiceName];

            var args = new List<string> { "docker", "run", "--rm", "--name", s.Container! };
            if (port is > 0)
                args.AddRange(["-p", $"{port}:{c.ContainerPort ?? port}"]);
            // -e NAME (no value) passes the value from Dev Runner's environment, so values stay off the command line.
            foreach (var k in envKeys)
                args.AddRange(["-e", k]);
            if (c.DockerArgs != null)
                args.AddRange(c.DockerArgs);
            args.Add(c.Image!.Trim());
            if (c.Args != null)
                args.AddRange(c.Args);
            return args;
        }

        private void StopContainers(IEnumerable<ServiceRunner> services)
        {
            var stops = services.Where(s => s.Config.IsContainer).Select(s => Task.Run(() => StopContainer(s))).ToArray();
            if (stops.Length > 0)
                Task.WaitAll(stops, TimeSpan.FromSeconds(20));
        }

        private void StopContainer(ServiceRunner s)
        {
            var c = s.Config;
            ShortProcess.Result r;
            if (c.IsDocker && s.Container != null)
                r = Docker.Run(["stop", "-t", "5", s.Container]);
            else if (c.IsCompose && s.ComposeFilePath != null)
                r = Docker.Run(["compose", "-f", s.ComposeFilePath, "stop", "-t", "5", c.ComposeServiceName], timeoutMs: 20000);
            else
                return;
            if (!r.Ok && !r.Error.Contains("No such container", StringComparison.OrdinalIgnoreCase))
                s.Logs.Add($"\x1b[33m[runner] docker couldn't stop it: {r.Error}\x1b[0m");
        }

        // Container memory and CPU come from `docker stats`, which is slow, so it runs in the background every few seconds.
        private void SampleContainer(ServiceRunner s, ServiceProcess sp)
        {
            RefreshDockerStats();
            var name = s.Container;
            var stats = name != null && _dockerStats.TryGetValue(name, out var st) ? st : null;
            var port = PortOf(s);
            var ports = port is > 0 ? new[] { port.Value } : [];
            if (stats == null)
            {
                s.Metrics = new ServiceMetrics(0, 0, 0, [], ports);
                return;
            }
            s.Metrics = new ServiceMetrics(stats.Memory, stats.Memory, Math.Clamp(stats.Cpu / Environment.ProcessorCount, 0, 100),
                                           [new ProcessSample(0, name!, stats.Memory, stats.Memory)], ports);
            s.PushHistory(stats.Memory);
        }

        private void RefreshDockerStats()
        {
            if ((DateTime.Now - _dockerStatsAt).TotalSeconds < 3 || Interlocked.Exchange(ref _dockerStatsBusy, 1) == 1)
                return;
            var compose = _services.Where(s => s.Proc != null && s.Config.IsCompose && s.Container == null && s.ComposeFilePath != null).ToList();
            Task.Run(() =>
            {
                try
                {
                    foreach (var s in compose)
                    {
                        var r = Docker.Run(["compose", "-f", s.ComposeFilePath!, "ps", "--format", "{{.Name}}", s.Config.ComposeServiceName]);
                        if (r.Ok && r.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() is { } n)
                            s.Container = n;
                    }
                    _dockerStats = Docker.AllStats();
                }
                finally
                {
                    _dockerStatsAt = DateTime.Now;
                    _dockerStatsBusy = 0;
                }
            });
        }
    }
}
