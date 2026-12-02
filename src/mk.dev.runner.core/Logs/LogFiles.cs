using System.Globalization;
using mk.helpers;

namespace mk.dev.runner.core.Logs
{
    public static class LogFiles
    {
        public static string Format(LogLine line)
        {
            return line.Time.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture) + " " + line.Text.StripAnsi();
        }
    }
}
