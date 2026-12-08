using System.Reflection;
using System.Text.Json.Nodes;
using mk.dev.runner.core.Remote;
using mk.helpers;

namespace mk.dev.runner.cli
{
    internal static class AppCommands
    {
        public static readonly string[] Subs = ["status", "start"];

        public static int Run(CliArgs a)
        {
            var sub = Commands.Sub(a, "app", Subs);
            a.Allow("app " + sub);
            a.NoMoreWords("app " + sub);
            var ping = AppLink.TrySend(new JsonObject { ["cmd"] = "ping" });
            if (sub == "start")
            {
                if (ping == null)
                    AppLink.Start();
                else
                    Output.Note("Dev Runner is already running.");
                ping ??= AppLink.TrySend(new JsonObject { ["cmd"] = "ping" });
            }
            if (ping == null)
            {
                if (Output.Json)
                    Output.Write(new JsonObject { ["running"] = false });
                else
                    Output.Line("Dev Runner isn't running. Start it with devrunner app start.");
                return ExitCodes.NoApp;
            }
            if (Output.Json)
            {
                ping["running"] = true;
                Output.WriteReply(ping);
            }
            else
                Output.Line($"Dev Runner {ping["version"].ReadString()} is running{(ping["dev"].ReadBool() == true ? " (DEV copy)" : "")}, process {ping["pid"].ReadInt()}.");
            return ExitCodes.Ok;
        }

        public static int Version(CliArgs a)
        {
            a.Allow("version");
            a.NoMoreWords("version");
            var mine = Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "dev build";
            var app = AppLink.TrySend(new JsonObject { ["cmd"] = "ping" })?["version"].ReadString();
            if (Output.Json)
                Output.Write(new JsonObject { ["cli"] = mine, ["app"] = app, ["dev"] = AppLink.IsDev });
            else
                Output.Line($"devrunner {mine}{(AppLink.IsDev ? " (DEV)" : "")}" + (app == null ? ", Dev Runner isn't running" : $", Dev Runner {app}"));
            return ExitCodes.Ok;
        }
    }
}
