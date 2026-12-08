using mk.dev.runner.core;
using mk.dev.runner.core.Remote;
using Xunit;

namespace mk.dev.runner.tests
{
    public class TargetsTests
    {
        private const string Config = """
            {
              "sections": ["App", "Admin"],
              "services": [
                { "key": "api", "name": "Public API", "type": "dotnet", "group": "App" },
                { "key": "web", "type": "npm", "group": "App" },
                { "key": "admin-api", "type": "dotnet", "group": "Admin" },
                { "key": "admin-web", "type": "npm", "group": "Admin" },
                { "key": "tools", "type": "command" }
              ]
            }
            """;

        private static List<string> Keys(Project p, string[] targets, string[]? sections = null)
        {
            return Targets.Resolve(p, targets, sections).Select(s => s.Key).ToList();
        }

        [Fact]
        public void NothingOrAllMeansEveryService()
        {
            using var t = new TempProject(Config);
            var p = Project.Load(t.ConfigPath);

            Assert.Equal(5, Keys(p, []).Count);
            Assert.Equal(5, Keys(p, ["all"]).Count);
        }

        [Fact]
        public void MatchesKeyNameSectionWildcardAndCommaLists()
        {
            using var t = new TempProject(Config);
            var p = Project.Load(t.ConfigPath);

            Assert.Equal(["api"], Keys(p, ["API"]));
            Assert.Equal(["api"], Keys(p, ["public api"]));
            Assert.Equal(["admin-api", "admin-web"], Keys(p, ["admin"]));
            Assert.Equal(["admin-api", "admin-web"], Keys(p, ["admin*"]));
            Assert.Equal(["api", "tools"], Keys(p, ["tools,api"]));
            Assert.Equal(["tools"], Keys(p, ["other"]));
        }

        [Fact]
        public void SectionOptionOnlyMatchesSections()
        {
            using var t = new TempProject(Config);
            var p = Project.Load(t.ConfigPath);

            Assert.Equal(["api", "web"], Keys(p, [], ["app"]));
            var e = Assert.Throws<RemoteError>(() => Keys(p, [], ["api"]));
            Assert.Equal(ExitCodes.NotFound, e.Code);
        }

        [Fact]
        public void UnknownTargetListsWhatThereIs()
        {
            using var t = new TempProject(Config);
            var p = Project.Load(t.ConfigPath);

            var e = Assert.Throws<RemoteError>(() => Keys(p, ["nope"]));

            Assert.Equal(ExitCodes.NotFound, e.Code);
            Assert.Contains("admin-web", e.Message);
            Assert.Contains("Admin", e.Message);
        }
    }
}
