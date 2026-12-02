using mk.helpers;

namespace mk.dev.runner.core
{
    public static class AppPaths
    {
        public const string FolderName = "mk.dev.runner";

        public static string SettingsName { get; set; } = FolderName;

        public static string SettingsDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), SettingsName);

        public static string LogsRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), SettingsName, "logs");

        public static string LocksDir => Path.Combine(Path.GetTempPath(), FolderName);

        public static string Safe(string name)
        {
            var slug = name.ToSlug();
            return slug.Length == 0 ? "x" : slug;
        }
    }
}
