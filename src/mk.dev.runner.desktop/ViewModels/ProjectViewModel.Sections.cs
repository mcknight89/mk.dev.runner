using System.Windows;
using mk.dev.runner.desktop.Views;

namespace mk.dev.runner.desktop.ViewModels
{
    // Sections of the services list: built from the config's "sections" and each service's "group",
    // and changed right in the main window (add, rename, move, remove, drag services between them).
    public sealed partial class ProjectViewModel
    {
        public Command AddSection => _addSection ??= new Command(DoAddSection, () => Runner != null);
        private Command? _addSection;

        public Command AddServiceHere => _addServiceHere ??= new Command(() => AddService(""), () => Runner != null);
        private Command? _addServiceHere;

        private void BuildSections()
        {
            var collapsed = (Entry.Collapsed ?? []).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var names = new List<string>();
            foreach (var n in Runner?.Project.Config.Sections ?? [])
                if (n.Trim() is { Length: > 0 } t && !names.Contains(t, StringComparer.OrdinalIgnoreCase))
                    names.Add(t);
            foreach (var s in Services)
                if (s.S.Config.GroupName is { Length: > 0 } g && !names.Contains(g, StringComparer.OrdinalIgnoreCase))
                    names.Add(g);

            Sections.Clear();
            foreach (var n in names)
                Sections.Add(new SectionViewModel(this, n, !collapsed.Contains(n)));
            var other = new SectionViewModel(this, "", !collapsed.Contains("")) { ShowHeader = names.Count > 0 };
            foreach (var s in Services)
            {
                var section = Sections.FirstOrDefault(x => x.Name.Equals(s.S.Config.GroupName, StringComparison.OrdinalIgnoreCase)) ?? other;
                section.Services.Add(s);
                s.Section = section;
            }
            // Services without a section go last, under "Other"; with no sections at all it's the whole list, no header.
            if (other.Services.Count > 0 || names.Count == 0)
                Sections.Add(other);
            foreach (var s in Sections)
                s.Refresh();
        }

        public void SaveCollapsed()
        {
            Entry.Collapsed = Sections.Where(s => s.ShowHeader && !s.IsExpanded).Select(s => s.Name).ToList();
            _main.SaveSettings();
        }

        private void DoAddSection()
        {
            var name = TextPromptWindow.Ask(Application.Current.MainWindow, "New section",
                "A heading to group services under, e.g. Web. Drag services into it afterwards.", "", "Add")?.Trim();
            if (string.IsNullOrEmpty(name))
                return;
            if (Sections.Any(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            {
                ChoiceWindow.Tell($"There's already a section called {name}", "Pick another name.");
                return;
            }
            SaveLayout([.. NamedSections(), name], Services.Select(s => (s, s.Section?.Name ?? "")));
        }

        public void RenameSection(SectionViewModel section)
        {
            var name = TextPromptWindow.Ask(Application.Current.MainWindow, "Rename section", "", section.Name)?.Trim();
            if (string.IsNullOrEmpty(name) || name == section.Name)
                return;
            if (Sections.Any(s => s != section && s.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            {
                ChoiceWindow.Tell($"There's already a section called {name}", "Pick another name.");
                return;
            }
            if (Entry.Collapsed?.RemoveAll(c => c.Equals(section.Name, StringComparison.OrdinalIgnoreCase)) > 0)
                Entry.Collapsed.Add(name);
            SaveLayout(NamedSections().Select(n => n == section.Name ? name : n),
                       Services.Select(s => (s, s.Section == section ? name : s.Section?.Name ?? "")));
        }

        public void MoveSection(SectionViewModel section, int delta)
        {
            var names = NamedSections().ToList();
            var at = names.IndexOf(section.Name);
            var to = at + delta;
            if (at < 0 || to < 0 || to >= names.Count)
                return;
            names.RemoveAt(at);
            names.Insert(to, section.Name);
            SaveLayout(names, ServicesInOrder(names).Select(s => (s, s.Section?.Name ?? "")));
        }

        public void RemoveSection(SectionViewModel section)
        {
            var count = section.Services.Count;
            if (count > 0 && !ChoiceWindow.Confirm($"Remove the {section.Name} section?",
                    $"Its {count} service{(count == 1 ? "" : "s")} move to Other. Nothing is deleted.", "Remove section"))
                return;
            SaveLayout(NamedSections().Where(n => n != section.Name),
                       Services.Select(s => (s, s.Section == section ? "" : s.Section?.Name ?? "")));
        }

        // Drops a service into a section, before another service or at the end.
        public void MoveService(ServiceViewModel svc, SectionViewModel target, ServiceViewModel? before)
        {
            if (before == svc)
                return;
            var layout = Sections.SelectMany(sec => sec.Services.Where(s => s != svc).Select(s => (s, Group: sec.Name))).ToList();
            var at = before != null ? layout.FindIndex(x => x.s == before) : -1;
            if (at < 0)
            {
                var last = layout.FindLastIndex(x => x.Group == target.Name);
                at = last >= 0 ? last + 1 : layout.Count;
            }
            layout.Insert(at, (svc, target.Name));

            // Show it there straight away; the reload after saving rebuilds the list the same way.
            svc.Section?.Services.Remove(svc);
            var inTarget = layout.Where(x => x.Group == target.Name).Select(x => x.s).ToList();
            target.Services.Insert(Math.Min(inTarget.IndexOf(svc), target.Services.Count), svc);
            svc.Section = target;
            if (!target.IsExpanded)
                target.IsExpanded = true;
            SaveLayout(NamedSections(), layout);
        }

        public void AddService(string section)
        {
            if (Runner is not { } runner)
                return;
            var w = new ProjectEditorWindow(this, null, single: true, newInSection: section) { Owner = Application.Current.MainWindow };
            w.ShowDialog();
            if (w.Saved)
                RunBackground(runner.ReloadProject, runner.SessionActive ? "Applying changes…" : "", "The changes couldn't be applied");
        }

        public void RemoveService(ServiceViewModel svc)
        {
            if (Runner is not { } runner)
                return;
            if (!ChoiceWindow.Confirm($"Remove {svc.Name} from this project?",
                    (svc.IsActive ? "It's stopped first. " : "") + "This takes it out of the project's config file.", "Remove"))
                return;
            try
            {
                runner.Project.RemoveService(svc.Key);
            }
            catch (Exception e)
            {
                ChoiceWindow.Problem($"{svc.Name} couldn't be removed", e.Message);
                return;
            }
            RunBackground(runner.ReloadProject, "", "The changes couldn't be applied");
        }

        private IEnumerable<string> NamedSections()
        {
            return Sections.Where(s => s.IsNamed).Select(s => s.Name);
        }

        private IEnumerable<ServiceViewModel> ServicesInOrder(IReadOnlyList<string> names)
        {
            foreach (var n in names)
                foreach (var s in Sections.First(x => x.Name == n).Services)
                    yield return s;
            foreach (var s in Sections.Where(x => !x.IsNamed).SelectMany(x => x.Services))
                yield return s;
        }

        private void SaveLayout(IEnumerable<string> sections, IEnumerable<(ServiceViewModel Service, string Group)> services)
        {
            if (Runner is not { } runner)
                return;
            try
            {
                runner.Project.SaveLayout(sections.ToList(), services.Select(x => (x.Service.Key, x.Group)).ToList());
            }
            catch (Exception e)
            {
                ChoiceWindow.Problem("The sections couldn't be saved", e.Message);
                return;
            }
            _main.SaveSettings();
            RunBackground(runner.ReloadProject, "", "The changes couldn't be applied");
        }
    }
}
