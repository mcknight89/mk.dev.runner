using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using mk.dev.runner.core.Config;
using mk.helpers;

namespace mk.dev.runner.core
{
    public enum EnvScope
    {
        Shared,
        Local,
    }

    public sealed partial class Project
    {
        public const string FolderConfigName = ".dev.json";

        public const string LocalDirName = ".devrunner";

        public string ConfigPath { get; }
        public string LocalPath { get; }
        public string ConfigDir { get; }
        public string Name { get; private set; } = "";
        public string RootDir { get; private set; } = "";

        public bool IsLegacy { get; }

        public string LogsDir => Path.Combine(AppPaths.LogsRoot, $"{AppPaths.Safe(Slug)}-{PathHelper.ShortHash(ConfigPath)}");

        private string Slug => IsLegacy ? NameFromFile(ConfigPath) : Path.GetFileName(ConfigDir);

        public string LockKey => PathHelper.ShortHash(ConfigPath);

        private string? _displayName;

        public bool IsPerFolderLayout { get; }

        public const string PerFolderConfigName = "dev.mjs.config.json";

        private static bool IsPerFolderFile(string path)
        {
            return Path.GetFileName(path).Equals(PerFolderConfigName, StringComparison.OrdinalIgnoreCase);
        }

        public ProjectConfig Config { get; private set; } = new();

        private JsonObject _cfg = new();
        private JsonObject _local = new();
        private readonly object _gate = new();

        public string? LocalProblem { get; private set; }

        [GeneratedRegex(@"^dev\.(.+)\.config\.json$", RegexOptions.IgnoreCase)]
        private static partial Regex DevConfigName();

        private Project(string configPath, string? displayName)
        {
            ConfigPath = Path.GetFullPath(configPath);
            ConfigDir = Path.GetDirectoryName(ConfigPath)!;
            _displayName = string.IsNullOrWhiteSpace(displayName) ? null : displayName;
            var file = Path.GetFileName(ConfigPath);
            IsPerFolderLayout = IsPerFolderFile(ConfigPath);
            IsLegacy = IsLegacyFile(ConfigPath);
            var m = DevConfigName().Match(file);
            LocalPath = !IsLegacy ? Path.Combine(ConfigDir, LocalDirName, "local.json")
                : IsPerFolderLayout ? Path.Combine(ConfigDir, "dev.mjs.env")
                : Path.Combine(ConfigDir, $"dev.{m.Groups[1].Value}.env");
        }

        public static Project Load(string configPath, string? displayName = null)
        {
            var p = new Project(configPath, displayName);
            p.Reload();
            return p;
        }

        public void SetDisplayName(string name)
        {
            _displayName = name;
            Name = name;
        }

        public static string? FolderConfigIn(string folder)
        {
            return FindConfigs(folder) is [var only] ? only : null;
        }

        public static List<string> FindConfigs(string folder)
        {
            try
            {
                return Directory.GetFiles(folder, "*.json")
                    .Where(IsConfigFile)
                    .OrderBy(f => Path.GetFileName(f).Equals(FolderConfigName, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                    .ThenBy(f => f, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }
            catch { return []; }
        }

        public static bool IsLegacyFile(string path)
        {
            return IsPerFolderFile(path) || DevConfigName().IsMatch(Path.GetFileName(path));
        }

        public static string NameFromFile(string configPath)
        {
            if (IsPerFolderFile(configPath))
                return Path.GetFileName(Path.GetDirectoryName(Path.GetFullPath(configPath))!);
            var file = Path.GetFileName(configPath);
            var m = DevConfigName().Match(file);
            return m.Success ? m.Groups[1].Value : Path.GetFileNameWithoutExtension(file);
        }

        public static bool IsConfigFile(string path)
        {
            return IsLegacyFile(path) || Path.GetFileName(path).Equals(FolderConfigName, StringComparison.OrdinalIgnoreCase);
        }

        public void Reload()
        {
            lock (_gate)
            {
                _cfg = Json.ReadObject(ConfigPath, missingIsEmpty: false);
                LocalProblem = null;
                try
                {
                    _local = Json.ReadObject(LocalPath, missingIsEmpty: true);
                }
                catch (Exception e)
                {
                    _local = new JsonObject();
                    LocalProblem = $"{Path.GetFileName(LocalPath)} can't be read ({e.Message}). This machine's settings are ignored until it's fixed, and nothing will be saved over it.";
                }

                var merged = (JsonObject)_cfg.DeepClone();
                if (_local["globals"] is JsonObject lg)
                    merged["globals"] = merged["globals"] is JsonObject cg ? cg.DeepMerge(lg) : lg.DeepClone();

                Config = merged.Deserialize<ProjectConfig>(Json.Options) ?? new ProjectConfig();
                Config.Globals ??= new GlobalsConfig();
                Config.Globals.DotnetMode = (Config.Globals.DotnetMode ?? "watch").Trim().ToLowerInvariant();
                Config.Services ??= [];
                foreach (var s in Config.Services)
                {
                    s.Type = (s.Type ?? "command").Trim().ToLowerInvariant();
                    if (string.IsNullOrWhiteSpace(s.Key))
                        s.Key = s.Name ?? $"svc{Config.Services.IndexOf(s) + 1}";
                    s.Dir = string.IsNullOrWhiteSpace(s.Dir) ? "." : s.Dir;
                }

                Name = _displayName ?? (!string.IsNullOrWhiteSpace(Config.Name) ? Config.Name! : IsLegacy ? NameFromFile(ConfigPath) : Path.GetFileName(ConfigDir));
                RootDir = string.IsNullOrWhiteSpace(Config.Root) ? ConfigDir : Path.GetFullPath(Path.Combine(ConfigDir, Config.Root!));
            }
        }

        public ServiceConfig? Service(string key)
        {
            return Config.Services.FirstOrDefault(s => s.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
        }

        // Named sections in the order they're shown: the "sections" list first, then any other service groups.
        public List<string> SectionNames()
        {
            var names = new List<string>();
            foreach (var n in Config.Sections ?? [])
                if (n.Trim() is { Length: > 0 } t && !names.Contains(t, StringComparer.OrdinalIgnoreCase))
                    names.Add(t);
            foreach (var s in Config.Services)
                if (s.GroupName is { Length: > 0 } g && !names.Contains(g, StringComparer.OrdinalIgnoreCase))
                    names.Add(g);
            return names;
        }

        public string ServiceDir(ServiceConfig svc)
        {
            return Path.GetFullPath(Path.Combine(RootDir, svc.Dir));
        }

        public string? SolutionPath =>
            string.IsNullOrWhiteSpace(Config.Globals.Solution) ? null : Path.GetFullPath(Path.Combine(RootDir, Config.Globals.Solution!));

        public bool IsManaged => Config.Globals.Mode == DotnetMode.Managed;


        private JsonObject? LocalService(string key)
        {
            return (_local["services"] as JsonObject)?[key] as JsonObject;
        }

        public bool IsEnabled(ServiceConfig svc)
        {
            lock (_gate)
            {
                return LocalService(svc.Key)?["enabled"].ReadBool() ?? svc.Enabled ?? true;
            }
        }

        public int? PortOf(ServiceConfig svc)
        {
            lock (_gate)
            {
                return LocalService(svc.Key)?["port"].ReadInt() ?? svc.DefaultPort;
            }
        }

        public string? UrlOf(ServiceConfig svc)
        {
            var port = PortOf(svc);
            if (!string.IsNullOrWhiteSpace(svc.Url))
                return svc.Url!.Replace("{port}", port?.ToString() ?? "");
            return port is > 0 ? $"http://localhost:{port}" : null;
        }

        public string? HealthUrlOf(ServiceConfig svc)
        {
            var path = svc.HealthOrDefault.Path?.Trim() ?? "";
            if (path.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                return path.Replace("{port}", PortOf(svc)?.ToString() ?? "");
            return HealthUrl(UrlOf(svc), path);
        }

        public static string? HealthUrl(string? address, string path)
        {
            if (address == null || path.Length == 0)
                return address;
            var host = Uri.TryCreate(address, UriKind.Absolute, out var u) ? u.GetLeftPart(UriPartial.Authority) : address.TrimEnd('/');
            return host + (path.StartsWith('/') ? path : "/" + path);
        }

        public void SetEnabled(ServiceConfig svc, bool enabled)
        {
            lock (_gate)
            {
                var o = _local.GetOrCreateObject("services").GetOrCreateObject(svc.Key);
                if (enabled == (svc.Enabled ?? true))
                    o.Remove("enabled");
                else
                    o["enabled"] = enabled;
                SaveLocal();
            }
        }

        // This machine's port for a service; null goes back to the config's defaultPort.
        public void SetLocalPort(ServiceConfig svc, int? port)
        {
            lock (_gate)
            {
                var o = _local.GetOrCreateObject("services").GetOrCreateObject(svc.Key);
                if (port == null)
                    o.Remove("port");
                else
                    o["port"] = port.Value;
                SaveLocal();
            }
        }

        public Dictionary<string, string> GetEnv(string? serviceKey, EnvScope scope)
        {
            lock (_gate)
            {
                if (scope == EnvScope.Shared)
                {
                    if (serviceKey == null)
                        return _cfg["env"].ToStringDictionary();
                    return (ConfigServiceNode(serviceKey)?["env"]).ToStringDictionary();
                }
                if (serviceKey == null)
                    return _local["env"].ToStringDictionary();
                return (LocalService(serviceKey)?["env"]).ToStringDictionary();
            }
        }

        public void SetEnv(string? serviceKey, EnvScope scope, IEnumerable<KeyValuePair<string, string>> values)
        {
            lock (_gate)
            {
                var map = values.ToJsonObject();
                if (scope == EnvScope.Shared)
                {
                    var target = serviceKey == null ? _cfg : ConfigServiceNode(serviceKey)
                                 ?? throw new KeyNotFoundException($"No service '{serviceKey}' in {Path.GetFileName(ConfigPath)}.");
                    if (map.Count == 0)
                        target.Remove("env");
                    else
                        target["env"] = map;
                    Json.WriteObject(ConfigPath, _cfg);
                    Reload();
                    return;
                }
                var t = serviceKey == null ? _local : _local.GetOrCreateObject("services").GetOrCreateObject(serviceKey);
                if (map.Count == 0)
                    t.Remove("env");
                else
                    t["env"] = map;
                SaveLocal();
            }
        }

        public bool ConfigHasComments => Json.HasComments(ConfigPath);

        public List<string> EnvFiles()
        {
            var dirs = new List<string> { RootDir };
            dirs.AddRange(Config.Services.Select(ServiceDir));
            var found = new List<string> { Path.Combine(RootDir, ".env") };
            foreach (var dir in dirs.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    found.AddRange(Directory.GetFiles(dir, ".env*").Order(StringComparer.OrdinalIgnoreCase));
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            return found.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        public List<string> EnvOrder()
        {
            lock (_gate)
            {
                return (_local["envOrder"] as JsonArray)?.Select(x => x.ReadString()).OfType<string>().ToList() ?? [];
            }
        }

        public void SetEnvOrder(List<string> order)
        {
            lock (_gate)
            {
                if (order.SequenceEqual(EnvOrder()))
                    return;
                _local["envOrder"] = new JsonArray(order.Select(x => (JsonNode?)JsonValue.Create(x)).ToArray());
                SaveLocal();
            }
        }

        public Dictionary<string, string> EffectiveEnv(ServiceConfig svc)
        {
            lock (_gate)
            {
                var env = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                void Add(Dictionary<string, string> m)
                {
                    foreach (var (k, v) in m)
                        env[k] = v;
                }
                Add(GetEnv(null, EnvScope.Shared));
                Add(GetEnv(null, EnvScope.Local));
                Add(GetEnv(svc.Key, EnvScope.Shared));
                Add(GetEnv(svc.Key, EnvScope.Local));
                return env;
            }
        }

        private JsonObject? ConfigServiceNode(string key)
        {
            return (_cfg["services"] as JsonArray)?.OfType<JsonObject>()
                .FirstOrDefault(o => (o["key"]?.GetValue<string>() ?? "").Equals(key, StringComparison.OrdinalIgnoreCase));
        }

        private void SaveLocal()
        {
            if (LocalProblem != null)
                throw new InvalidOperationException(LocalProblem);
            if (_local["services"] is JsonObject svcs)
            {
                foreach (var k in svcs.Where(kv => kv.Value is JsonObject o && o.Count == 0).Select(kv => kv.Key).ToList())
                    svcs.Remove(k);
                if (svcs.Count == 0)
                    _local.Remove("services");
            }
            foreach (var k in new[] { "globals", "env" })
                if (_local[k] is JsonObject o && o.Count == 0)
                    _local.Remove(k);

            Json.WriteObject(LocalPath, _local);
            if (!IsLegacy)
                KeepOutOfGit(Path.GetDirectoryName(LocalPath)!);
            Reload();
        }

        private static void KeepOutOfGit(string dir)
        {
            try
            {
                var gi = Path.Combine(dir, ".gitignore");
                if (!File.Exists(gi))
                    File.WriteAllText(gi, "# Dev Runner: this machine's choices and secrets. Never committed.\n*\n");
            }
            catch { }
        }

        public static string CreateNew(string dir)
        {
            var path = Path.Combine(Path.GetFullPath(dir), FolderConfigName);
            if (File.Exists(path))
                throw new IOException($"{path} already exists.");
            var cfg = new JsonObject
            {
                ["globals"] = new JsonObject { ["dotnetMode"] = "watch" },
                ["services"] = new JsonArray(),
            };
            Json.WriteObject(path, cfg);
            return path;
        }
    }
}
