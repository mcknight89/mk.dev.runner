using mk.dev.runner.core.Logs;
using Xunit;

namespace mk.dev.runner.tests
{
    public class RunLogsTests : IDisposable
    {
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "runlogs-" + Guid.NewGuid().ToString("N"));
        private readonly DateTime _now = new(2026, 11, 24, 12, 0, 0);

        public RunLogsTests()
        {
            Directory.CreateDirectory(_dir);
        }

        public void Dispose()
        {
            Directory.Delete(_dir, true);
        }

        private string Run(DateTime started, bool crashed = false)
        {
            var path = RunLogs.NewPath(_dir, started);
            File.WriteAllText(path, "x");
            if (crashed)
                RunLogs.MarkCrashed(path);
            return path;
        }

        [Fact]
        public void KeepsTheNewestRunsAndEveryCrash()
        {
            for (var i = 0; i < 14; i++)
                Run(_now.AddHours(-i), crashed: i == 12);

            RunLogs.Prune(_dir, 10, null, _now);
            var left = RunLogs.List(_dir);

            Assert.Equal(11, left.Count);
            Assert.Equal(_now, left[0].Started);
            Assert.Contains(left, r => r.Crashed && r.Started == _now.AddHours(-12));
        }

        [Fact]
        public void DropsRunsOlderThanAWeekEvenIfCrashed()
        {
            Run(_now.AddDays(-8), crashed: true);
            Run(_now.AddDays(-1));

            RunLogs.Prune(_dir, 10, null, _now);

            Assert.Single(RunLogs.List(_dir));
        }

        [Fact]
        public void TwoRunsInTheSameSecondGetTheirOwnFiles()
        {
            var a = Run(_now);
            var b = Run(_now);

            Assert.NotEqual(a, b);
            Assert.Equal(2, RunLogs.List(_dir).Count);
        }

        [Fact]
        public void TheCurrentRunIsNeverDeleted()
        {
            var current = Run(_now.AddDays(-9));

            RunLogs.Prune(_dir, 1, current, _now);

            Assert.True(File.Exists(current));
        }
    }
}
