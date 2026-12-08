using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace mk.dev.runner.desktop
{
    // Puts the install folder on the user's PATH so devrunner works in any new terminal. Not for DEV copies.
    internal static class CommandLinePath
    {
        private const int HWND_BROADCAST = 0xffff;
        private const int WM_SETTINGCHANGE = 0x001A;
        private const int SMTO_ABORTIFHUNG = 0x0002;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessageTimeout(IntPtr hWnd, int msg, IntPtr wParam, string lParam, int flags, int timeoutMs, out IntPtr result);

        public static void Apply(bool add)
        {
            var dir = AppContext.BaseDirectory.TrimEnd('\\');
            using var key = Registry.CurrentUser.OpenSubKey("Environment", writable: true);
            if (key == null)
                return;
            // read unexpanded so entries like %USERPROFILE%\bin stay as they are
            var current = key.GetValue("Path", "", RegistryValueOptions.DoNotExpandEnvironmentNames) as string ?? "";
            var parts = current.Split(';', StringSplitOptions.RemoveEmptyEntries).ToList();
            var has = parts.Any(p => p.TrimEnd('\\').Equals(dir, StringComparison.OrdinalIgnoreCase));
            if (add == has)
                return;
            if (add)
                parts.Add(dir);
            else
                parts.RemoveAll(p => p.TrimEnd('\\').Equals(dir, StringComparison.OrdinalIgnoreCase));
            key.SetValue("Path", string.Join(";", parts), RegistryValueKind.ExpandString);
            SendMessageTimeout(HWND_BROADCAST, WM_SETTINGCHANGE, IntPtr.Zero, "Environment", SMTO_ABORTIFHUNG, 2000, out _);
        }
    }
}
