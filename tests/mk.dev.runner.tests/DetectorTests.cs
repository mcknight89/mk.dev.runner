using System.Text.Json.Nodes;
using mk.dev.runner.core;
using mk.helpers;
using Xunit;

namespace mk.dev.runner.tests
{
    public class DetectorTests
    {
        [Fact]
        public void FindsWebProjectsNpmScriptsAndComposeServices()
        {
            using var t = new TempProject("{}");
            t.Write("Shop.sln", "");
            t.Write("src/Shop.Api/Shop.Api.csproj", """<Project Sdk="Microsoft.NET.Sdk.Web"></Project>""");
            t.Write("src/Shop.Api/Properties/launchSettings.json", """
                { "profiles": { "https": { "applicationUrl": "https://localhost:7001;http://localhost:5001" } } }
                """);
            t.Write("src/Shop.Lib/Shop.Lib.csproj", """<Project Sdk="Microsoft.NET.Sdk"></Project>""");
            t.Write("web/package.json", """{ "name": "shop-web", "scripts": { "start": "vite" } }""");
            t.Write("web/node_modules/x/package.json", """{ "name": "x", "scripts": { "dev": "x" } }""");
            t.Write("compose.yaml", "services:\n  db:\n    image: postgres\n  cache:\n    image: redis\nvolumes:\n  data:\n");

            var config = ProjectDetector.Detect(t.Dir);
            var services = (config["services"] as JsonArray)!.OfType<JsonObject>().ToList();

            Assert.Equal("Shop.sln", config["globals"]?["solution"].ReadString());
            Assert.Equal(["cache", "db", "shop-api", "shop-web"], services.Select(s => s["key"].ReadString()).Order());
            var api = services.Single(s => s["key"].ReadString() == "shop-api");
            Assert.Equal("src/Shop.Api", api["dir"].ReadString());
            Assert.Equal(5001, api["defaultPort"].ReadInt());
            Assert.Equal("start", services.Single(s => s["key"].ReadString() == "shop-web")["script"].ReadString());
        }

        [Fact]
        public void ComposeServicesAreTheTopLevelOnesOnly()
        {
            var lines = "version: '3'\nservices:\n  # comment\n  web:\n    ports:\n      - \"80:80\"\n  \"db\":\n    environment:\n      x: y\nnetworks:\n  front:\n".Split('\n');

            Assert.Equal(["web", "db"], ProjectDetector.ComposeServices(lines));
        }
    }
}
