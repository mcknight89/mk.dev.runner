using System.Globalization;

namespace mk.dev.runner.core.Logs
{
    public static class RunLogs
    {
        private const string StampFormat = "yyyy-MM-dd_HH-mm-ss";
        private const string CrashedSuffix = "_crashed";

        public static readonly TimeSpan MaxAge = TimeSpan.FromDays(7);

        public static string NewPath(string dir, DateTime started)
        {
            var stamp = started.ToString(StampFormat, CultureInfo.InvariantCulture);
            var path = Path.Combine(dir, stamp + ".log");
            for (var n = 2; File.Exists(path) || File.Exists(CrashedPath(path)); n++)
                path = Path.Combine(dir, $"{stamp}-{n}.log");
            return path;
        }

        public static List<RunLog> List(string dir)
        {
            if (!Directory.Exists(dir))
                return [];
            try
            {
                return Directory.EnumerateFiles(dir, "*.log")
                    .Select(Read)
                    .OfType<RunLog>()
                    .OrderByDescending(r => r.Started)
                    .ThenByDescending(r => r.Path, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }
            catch (IOException)
            {
                return [];
            }
            catch (UnauthorizedAccessException)
            {
                return [];
            }
        }

        public static void MarkCrashed(string path)
        {
            try
            {
                if (File.Exists(path) && !Path.GetFileNameWithoutExtension(path).EndsWith(CrashedSuffix))
                    File.Move(path, CrashedPath(path));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        public static void Prune(string dir, int keep, string? current, DateTime now)
        {
            var normal = 0;
            foreach (var run in List(dir))
            {
                if (string.Equals(run.Path, current, StringComparison.OrdinalIgnoreCase))
                {
                    normal++;
                    continue;
                }
                var tooOld = now - run.Started > MaxAge;
                var tooMany = !run.Crashed && ++normal > Math.Max(1, keep);
                if (!tooOld && !tooMany)
                    continue;
                try
                {
                    File.Delete(run.Path);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        private static RunLog? Read(string path)
        {
            var name = Path.GetFileNameWithoutExtension(path);
            if (name.Length < StampFormat.Length
                || !DateTime.TryParseExact(name[..StampFormat.Length], StampFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var started))
                return null;
            return new RunLog(path, started, name.EndsWith(CrashedSuffix));
        }

        private static string CrashedPath(string path)
        {
            return Path.Combine(Path.GetDirectoryName(path)!, Path.GetFileNameWithoutExtension(path) + CrashedSuffix + ".log");
        }
    }
}
