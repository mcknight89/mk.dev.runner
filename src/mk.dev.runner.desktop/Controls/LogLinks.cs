using System.Text.RegularExpressions;

namespace mk.dev.runner.desktop.Controls
{
    public static partial class LogLinks
    {
        private static readonly string[] AnyHost = ["://*:", "://+:", "://0.0.0.0:", "://[::]:"];

        [GeneratedRegex(@"https?://[^\s""'<>`]+", RegexOptions.IgnoreCase)]
        private static partial Regex UrlPattern();

        public static List<LogLink> Find(string text)
        {
            var found = new List<LogLink>();
            if (!text.Contains("://"))
                return found;
            foreach (Match m in UrlPattern().Matches(text))
            {
                var shown = m.Value.TrimEnd('.', ',', ';', ':', '!', '?');
                if (shown.EndsWith(')') && !shown.Contains('('))
                    shown = shown[..^1];
                if (shown.EndsWith(']') && !shown.Contains('['))
                    shown = shown[..^1];
                var url = AnyHost.Aggregate(shown, (u, any) => u.Replace(any, "://localhost:"));
                if (Uri.TryCreate(url, UriKind.Absolute, out _))
                    found.Add(new LogLink(m.Index, m.Index + shown.Length, url));
            }
            return found;
        }
    }
}
