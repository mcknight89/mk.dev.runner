using mk.dev.runner.cli;
using mk.dev.runner.core.Remote;
using Xunit;

namespace mk.dev.runner.tests
{
    public class CliArgsTests
    {
        [Fact]
        public void ReadsWordsOptionsAndShortForms()
        {
            var a = CliArgs.Parse(["logs", "api,web", "-n", "50", "--grep=fail", "-f", "--json"]);

            Assert.Equal("logs", a.Next());
            Assert.Equal(["api,web"], a.Words);
            Assert.Equal(50, a.Int("lines"));
            Assert.Equal("fail", a.Value("grep"));
            Assert.True(a.Has("follow"));
            Assert.True(a.Has("json"));
        }

        [Fact]
        public void RepeatedOptionsKeepEveryValue()
        {
            var a = CliArgs.Parse(["service", "add", "x", "--arg", "one", "--arg", "two"]);

            Assert.Equal(["one", "two"], a.Values("arg"));
        }

        [Fact]
        public void EverythingAfterDoubleDashIsAWord()
        {
            var a = CliArgs.Parse(["__complete", "--current=st", "--", "start", "--section"]);

            Assert.Equal("st", a.Value("current"));
            Assert.Equal(["__complete", "start", "--section"], a.Words);
        }

        [Fact]
        public void UnknownOptionsAndMissingValuesAreUsageErrors()
        {
            Assert.Equal(ExitCodes.Usage, Assert.Throws<RemoteError>(() => CliArgs.Parse(["-z"])).Code);
            Assert.Equal(ExitCodes.Usage, Assert.Throws<RemoteError>(() => CliArgs.Parse(["logs", "--lines"])).Code);
            Assert.Equal(ExitCodes.Usage, Assert.Throws<RemoteError>(() => CliArgs.Parse(["start", "--wait=yes"])).Code);
            var a = CliArgs.Parse(["start", "--wiat"]);
            Assert.Equal(ExitCodes.Usage, Assert.Throws<RemoteError>(() => a.Allow("start", "wait")).Code);
        }
    }
}
