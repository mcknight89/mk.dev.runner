using System.Collections.ObjectModel;
using System.Windows.Media;
using mk.dev.runner.core;

namespace mk.dev.runner.desktop.ViewModels
{
    // A section of the services list (a service's "group" in the config). Name "" holds the services without one.
    public sealed class SectionViewModel : Observable
    {
        public SectionViewModel(ProjectViewModel owner, string name, bool expanded)
        {
            Owner = owner;
            Name = name;
            _expanded = expanded;
            Services.CollectionChanged += (_, _) => Raise(nameof(IsEmpty));
            Toggle = new Command(() => IsExpanded = !IsExpanded);
            StartStop = new Command(() =>
            {
                var idx = Services.Select(s => s.S.Index).ToList();
                if (IsActive)
                    Owner.Runner?.StopServices(idx);
                else if (Owner.Runner is { } r)
                    Owner.RunBackground(() => r.StartServices(idx), "Starting…");
            }, () => Owner.Runner != null && Services.Any(s => s.Enabled || s.IsActive));
            AddService = new Command(() => Owner.AddService(Name));
            Rename = new Command(() => Owner.RenameSection(this), () => IsNamed);
            MoveUp = new Command(() => Owner.MoveSection(this, -1), () => IsNamed && Owner.Sections.IndexOf(this) > 0);
            MoveDown = new Command(() => Owner.MoveSection(this, +1), () => IsNamed && Owner.Sections.IndexOf(this) < Owner.Sections.Count(s => s.IsNamed) - 1);
            Remove = new Command(() => Owner.RemoveSection(this), () => IsNamed);
        }

        public ProjectViewModel Owner { get; }
        public string Name { get; }
        public bool IsNamed => Name.Length > 0;
        public string Title => IsNamed ? Name : "Other";
        public ObservableCollection<ServiceViewModel> Services { get; } = [];
        public bool IsEmpty => Services.Count == 0;

        // A project with no named sections shows its services without a header, as before.
        private bool _showHeader = true;
        public bool ShowHeader { get => _showHeader; set => Set(ref _showHeader, value); }

        public Command Toggle { get; }
        public Command StartStop { get; }
        public Command AddService { get; }
        public Command Rename { get; }
        public Command MoveUp { get; }
        public Command MoveDown { get; }
        public Command Remove { get; }

        private bool _expanded;
        public bool IsExpanded
        {
            get => _expanded || !ShowHeader;
            set
            {
                if (Set(ref _expanded, value))
                    Owner.SaveCollapsed();
            }
        }

        private bool _isDropTarget;
        public bool IsDropTarget { get => _isDropTarget; set => Set(ref _isDropTarget, value); }

        private bool _isActive;
        public bool IsActive { get => _isActive; private set => Set(ref _isActive, value); }

        private string _status = "";
        public string StatusText { get => _status; private set => Set(ref _status, value); }

        private Brush _brush = Brushes.Gray;
        public Brush StatusBrush { get => _brush; private set => Set(ref _brush, value); }

        public void Refresh()
        {
            IsActive = Services.Any(s => s.IsActive);
            var total = Services.Count(s => s.Enabled);
            var running = Services.Count(s => s.State == ServiceState.Running && !s.S.NotResponding);
            var deaf = Services.Count(s => s.State == ServiceState.Running && s.S.NotResponding);
            var bad = Services.Any(s => s.State is ServiceState.Crashed or ServiceState.Failed);
            var busy = Services.Any(s => s.IsBusy);

            if (!IsActive && !bad)
            {
                StatusText = Services.Count == 0 ? "empty" : $"{Services.Count} service{(Services.Count == 1 ? "" : "s")}";
                StatusBrush = Palette.Brush(Palette.Off);
                return;
            }
            var text = $"{running}/{total} running";
            if (deaf > 0)
                text += $" · {deaf} not responding";
            if (bad)
                text += " · problem";
            StatusText = text;
            StatusBrush = Palette.Brush(bad ? Palette.Bad : deaf > 0 ? Palette.Warn : busy ? Palette.Info : running > 0 ? Palette.Good : Palette.Off);
        }
    }
}
