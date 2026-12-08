using System.Text.RegularExpressions;
using mk.helpers;

namespace mk.dev.runner.core.Logs
{
    // "Errors only": lines that mention an error, but not "0 errors".
    public static class LogFilter
    {
        private static readonly Regex ErrorWord = new(@"\b(error|errors|fail|failed|failure|exception|fatal|crash|crashed|unhandled)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex NoErrors = new(@"\b0 (error|errors|failed)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static bool IsError(string text)
        {
            var plain = text.StripAnsi();
            return ErrorWord.IsMatch(plain) && !NoErrors.IsMatch(plain);
        }
    }
}
