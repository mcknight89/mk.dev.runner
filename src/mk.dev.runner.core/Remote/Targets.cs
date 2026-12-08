using System.Text.RegularExpressions;
using mk.dev.runner.core.Config;

namespace mk.dev.runner.core.Remote
{
    // a target is a service key or name, a section, "all" or a wildcard like 'admin*', comma separated.
    // nothing named means the whole project
    public static class Targets
    {
        public const string OtherSection = "Other";

        // targets are services or sections; sections (from --section) are only matched as sections
        public static List<ServiceConfig> Resolve(Project project, IReadOnlyList<string> targets, IReadOnlyList<string>? sections = null)
        {
            var services = project.Config.Services;
            var words = Split(targets);
            var sectionWords = Split(sections ?? []);
            if (words.Count + sectionWords.Count == 0 || words.Any(w => w.Equals("all", StringComparison.OrdinalIgnoreCase)))
                return [.. services];
            var picked = new HashSet<ServiceConfig>();
            foreach (var (w, sectionsOnly) in words.Select(w => (w, false)).Concat(sectionWords.Select(w => (w, true))))
            {
                var found = Match(project, w, sectionsOnly);
                if (found == null)
                    throw new RemoteError(ExitCodes.NotFound, NotFoundMessage(project, w, sectionsOnly));
                picked.UnionWith(found);
            }
            return services.Where(picked.Contains).ToList();
        }

        private static List<string> Split(IEnumerable<string> words)
        {
            return words.SelectMany(t => t.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)).ToList();
        }

        private static List<ServiceConfig>? Match(Project project, string word, bool sectionsOnly)
        {
            var services = project.Config.Services;
            if (word.IndexOfAny(['*', '?']) >= 0)
            {
                var pattern = new Regex("^" + Regex.Escape(word).Replace(@"\*", ".*").Replace(@"\?", ".") + "$", RegexOptions.IgnoreCase);
                var hits = services.Where(s => pattern.IsMatch(s.GroupName) || !sectionsOnly && (pattern.IsMatch(s.Key) || pattern.IsMatch(s.DisplayName))).ToList();
                return hits.Count > 0 ? hits : null;
            }
            if (!sectionsOnly)
            {
                var one = services.FirstOrDefault(s => s.Key.Equals(word, StringComparison.OrdinalIgnoreCase))
                          ?? services.FirstOrDefault(s => s.DisplayName.Equals(word, StringComparison.OrdinalIgnoreCase));
                if (one != null)
                    return [one];
            }
            var section = project.SectionNames().FirstOrDefault(n => n.Equals(word, StringComparison.OrdinalIgnoreCase))
                          ?? (word.Equals(OtherSection, StringComparison.OrdinalIgnoreCase) ? "" : null);
            if (section == null)
                return null;
            return services.Where(s => s.GroupName.Equals(section, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        public static string NotFoundMessage(Project project, string word, bool sectionsOnly)
        {
            var sections = project.SectionNames();
            var known = sectionsOnly ? "" : $" Services: {List(project.Config.Services.Select(s => s.Key))}.";
            return $"No {(sectionsOnly ? "section" : "service or section")} called '{word}'.{known}"
                   + (sections.Count > 0 ? $" Sections: {List(sections)}." : "");
        }

        private static string List(IEnumerable<string> names)
        {
            var all = names.ToList();
            return all.Count == 0 ? "none" : string.Join(", ", all);
        }
    }
}
