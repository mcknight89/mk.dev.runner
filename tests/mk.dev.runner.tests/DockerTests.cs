using mk.dev.runner.core;
using mk.dev.runner.core.Runtime;
using Xunit;

namespace mk.dev.runner.tests
{
    public class DockerTests
    {
        [Theory]
        [InlineData("12.5MiB", 13107200)]
        [InlineData("1.5GiB", 1610612736)]
        [InlineData("900kB", 900000)]
        [InlineData("0B", 0)]
        [InlineData("nonsense", 0)]
        public void DockerSizesAreRead(string text, long bytes)
        {
            Assert.Equal(bytes, Docker.ParseBytes(text));
        }

        [Fact]
        public void ContainerNamesOnlyUseAllowedCharacters()
        {
            Assert.Equal("devrunner-my-shop-api-abc123", Docker.ContainerName("My Shop-api-abc123"));
        }

        [Fact]
        public void DockerAndComposeSettingsAreSavedAndReadBack()
        {
            using var t = new TempProject("""{ "services": [ { "key": "db", "type": "command", "cmd": "x" } ] }""");
            var p = Project.Load(t.ConfigPath);
            var def = p.ReadDefinition();
            var db = def.Services[0];
            db.Type = "docker";
            db.Image = "postgres:16";
            db.Port = 5433;
            db.ContainerPort = 5432;
            db.DockerArgs = "-v pgdata:/var/lib/postgresql/data";
            def.Services.Add(new ServiceDefinition { Key = "cache", Name = "Cache", Type = "compose", ComposeService = "redis", Group = "Data" });
            p.SaveDefinition(def);

            var back = Project.Load(t.ConfigPath);
            var c = back.Service("db")!;
            Assert.True(c.IsDocker);
            Assert.Equal("postgres:16", c.Image);
            Assert.Equal(5432, c.ContainerPort);
            Assert.Equal(["-v", "pgdata:/var/lib/postgresql/data"], c.DockerArgs);
            Assert.Null(c.Cmd);
            var cache = back.Service("cache")!;
            Assert.True(cache.IsCompose);
            Assert.Equal("redis", cache.ComposeServiceName);
            Assert.Equal("Data", cache.GroupName);
        }

        [Fact]
        public void LayoutSavesSectionsOrderAndGroups()
        {
            using var t = new TempProject("""{ "services": [ { "key": "a", "cmd": "x" }, { "key": "b", "cmd": "x" }, { "key": "c", "cmd": "x" } ] }""");
            var p = Project.Load(t.ConfigPath);

            p.SaveLayout(["Web", "Empty"], [("c", "Web"), ("a", ""), ("b", "Web")]);

            var back = Project.Load(t.ConfigPath);
            Assert.Equal(["c", "a", "b"], back.Config.Services.Select(s => s.Key));
            Assert.Equal(["Web", "Empty"], back.Config.Sections);
            Assert.Equal("Web", back.Service("c")!.GroupName);
            Assert.Equal("", back.Service("a")!.GroupName);
        }
    }
}
