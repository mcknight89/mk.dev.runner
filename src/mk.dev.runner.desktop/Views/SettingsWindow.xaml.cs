using System.Windows;
using mk.dev.runner.core;
using mk.dev.runner.core.Remote;
using mk.dev.runner.desktop.ViewModels;

namespace mk.dev.runner.desktop.Views
{
    public partial class SettingsWindow : Window
    {
        private static readonly string[] AiValues = [AiAccess.Full, AiAccess.Read, AiAccess.Off];
        private static readonly string[] AiLabels = ["Everything: run services and edit .dev.json", "Read only: status, logs and config", "Nothing: AI access off"];

        private readonly MainViewModel _vm;

        public SettingsWindow(MainViewModel vm)
        {
            InitializeComponent();
            _vm = vm;
            var s = vm.Settings;
            StartWithWindows.IsChecked = s.StartWithWindows;
            StartMinimized.IsChecked = s.StartMinimized;
            CloseToTray.IsChecked = s.CloseToTray;
            Notifications.IsChecked = s.Notifications;
            CheckForUpdates.IsChecked = s.CheckForUpdates;
            DevChannel.IsChecked = vm.Updates.WantsDev;
            StartMinimized.IsEnabled = s.StartWithWindows;
            Pages.SelectedIndex = 0;
            AiAccessBox.ItemsSource = AiLabels;
            AiAccessBox.SelectedIndex = Array.IndexOf(AiValues, AiAccess.Level(s.AiAccess));
            foreach (var box in new[] { StartWithWindows, StartMinimized, CloseToTray, Notifications, CheckForUpdates, DevChannel })
            {
                box.Checked += Changed;
                box.Unchecked += Changed;
            }

            var u = vm.Updates;
            Version.Text = $"Version {u.CurrentVersion}" + (u.IsInstalled ? "" : " (not installed)");
            CheckNow.IsEnabled = u.IsInstalled;
            UpdateStatus.Text = u.Status;
            u.PropertyChanged += OnUpdates;
            Closed += (_, _) => u.PropertyChanged -= OnUpdates;
        }

        private void OnUpdates(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            UpdateStatus.Text = _vm.Updates.Status;
            UpdateStatus.ToolTip = string.IsNullOrEmpty(_vm.Updates.StatusDetail) ? null : _vm.Updates.StatusDetail;
            CheckNow.IsEnabled = _vm.Updates.IsInstalled && !_vm.Updates.Busy;
        }

        private async void CheckNow_Click(object sender, RoutedEventArgs e)
        {
            await _vm.Updates.CheckAsync(manual: true);
        }

        private void Changed(object sender, RoutedEventArgs e)
        {
            var s = _vm.Settings;
            if (sender == StartWithWindows)
            {
                try
                {
                    StartupRegistration.Apply(StartWithWindows.IsChecked == true);
                }
                catch (Exception ex)
                {
                    ChoiceWindow.Problem("Start with Windows couldn't be changed", ex.Message);
                    StartWithWindows.IsChecked = s.StartWithWindows;
                    return;
                }
                s.StartWithWindows = StartWithWindows.IsChecked == true;
                StartMinimized.IsEnabled = s.StartWithWindows;
            }
            s.StartMinimized = StartMinimized.IsChecked == true;
            s.CloseToTray = CloseToTray.IsChecked == true;
            s.Notifications = Notifications.IsChecked == true;
            s.CheckForUpdates = CheckForUpdates.IsChecked == true;
            var channel = DevChannel.IsChecked == true ? "dev" : "stable";
            if (channel != (_vm.Updates.WantsDev ? "dev" : "stable"))
            {
                s.UpdateChannel = channel;
                _vm.Updates.ChannelChanged();
            }
            _vm.SaveSettings();
        }

        private void Pages_Changed(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            var pages = new FrameworkElement[] { GeneralPage, AiPage, UpdatesPage, HelpPage };
            for (var i = 0; i < pages.Length; i++)
                pages[i].Visibility = i == Pages.SelectedIndex ? Visibility.Visible : Visibility.Collapsed;
        }

        private void AiAccess_Changed(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (!IsLoaded || AiAccessBox.SelectedIndex < 0)
                return;
            _vm.Settings.AiAccess = AiValues[AiAccessBox.SelectedIndex];
            _vm.SaveSettings();
        }

        private void AddToClaudeDesktop_Click(object sender, RoutedEventArgs e)
        {
            var path = ClaudeSetup.DesktopConfigPath();
            if (path == null)
            {
                ChoiceWindow.Problem("Claude Desktop isn't installed", "Install it from claude.ai/download, open it once, then try again.");
                return;
            }
            try
            {
                ClaudeSetup.AddToDesktop(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                ChoiceWindow.Problem("Couldn't add Dev Runner to Claude Desktop", ex.Message);
                return;
            }
            ChoiceWindow.Tell("Added to Claude Desktop", $"Quit Claude Desktop from its tray icon and open it again, then ask it about your projects.\n\nSaved in {path}");
        }

        private void CopyClaudeCode_Click(object sender, RoutedEventArgs e)
        {
            Clipboard.SetText(ClaudeSetup.ClaudeCodeCommand);
            ChoiceWindow.Tell("Copied", "Paste it into a terminal to add Dev Runner to Claude Code:\n\n" + ClaudeSetup.ClaudeCodeCommand);
        }

        private void OpenFolder_Click(object sender, RoutedEventArgs e)
        {
            Shell.Open(AppSettings.Dir);
        }

        private void ReportBug_Click(object sender, RoutedEventArgs e)
        {
            BugReport.Open(_vm.Updates.CurrentVersion);
        }

        private void OpenLogs_Click(object sender, RoutedEventArgs e)
        {
            Directory.CreateDirectory(AppPaths.LogsRoot);
            Shell.Open(AppPaths.LogsRoot);
        }
    }
}
