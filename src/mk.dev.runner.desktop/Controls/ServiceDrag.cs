using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using mk.dev.runner.desktop.ViewModels;

namespace mk.dev.runner.desktop.Controls
{
    // Drag a service card into another section, or to another place in its own.
    // Set IsSource on a section's list of cards and IsTarget on the section's box.
    public static class ServiceDrag
    {
        public static readonly DependencyProperty IsSourceProperty =
            DependencyProperty.RegisterAttached("IsSource", typeof(bool), typeof(ServiceDrag), new PropertyMetadata(false, OnIsSource));

        public static readonly DependencyProperty IsTargetProperty =
            DependencyProperty.RegisterAttached("IsTarget", typeof(bool), typeof(ServiceDrag), new PropertyMetadata(false, OnIsTarget));

        public static bool GetIsSource(DependencyObject d) => (bool)d.GetValue(IsSourceProperty);
        public static void SetIsSource(DependencyObject d, bool value) => d.SetValue(IsSourceProperty, value);
        public static bool GetIsTarget(DependencyObject d) => (bool)d.GetValue(IsTargetProperty);
        public static void SetIsTarget(DependencyObject d, bool value) => d.SetValue(IsTargetProperty, value);

        private static Point _start;
        private static ServiceViewModel? _pressed;
        private static ServiceViewModel? _marked;

        private static void OnIsSource(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not UIElement el || e.NewValue is not true)
                return;
            el.PreviewMouseLeftButtonDown += (_, args) =>
            {
                _pressed = OnControl(args.OriginalSource as DependencyObject) ? null : CardAt(args.OriginalSource as DependencyObject);
                _start = args.GetPosition(null);
            };
            el.PreviewMouseLeftButtonUp += (_, _) => _pressed = null;
            el.PreviewMouseMove += (_, args) =>
            {
                if (_pressed is not { } svc || args.LeftButton != MouseButtonState.Pressed)
                    return;
                var moved = args.GetPosition(null) - _start;
                if (Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance * 2 && Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance * 2)
                    return;
                _pressed = null;
                DragDrop.DoDragDrop(el, new DataObject(typeof(ServiceViewModel), svc), DragDropEffects.Move);
                Clear(null);
            };
        }

        private static void OnIsTarget(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not FrameworkElement el || e.NewValue is not true)
                return;
            el.AllowDrop = true;
            el.DragOver += (_, args) =>
            {
                args.Handled = true;
                if (args.Data.GetData(typeof(ServiceViewModel)) is not ServiceViewModel || el.DataContext is not SectionViewModel section)
                {
                    args.Effects = DragDropEffects.None;
                    return;
                }
                args.Effects = DragDropEffects.Move;
                section.IsDropTarget = true;
                Mark(Before(args, section));
            };
            el.DragLeave += (_, args) =>
            {
                // Also fires when moving between the cards inside; the next DragOver marks it again.
                if (el.DataContext is SectionViewModel section)
                    Clear(section);
            };
            el.Drop += (_, args) =>
            {
                args.Handled = true;
                if (args.Data.GetData(typeof(ServiceViewModel)) is not ServiceViewModel svc || el.DataContext is not SectionViewModel section)
                    return;
                var before = Before(args, section);
                Clear(section);
                section.Owner.MoveService(svc, section, before);
            };
        }

        // The card the drop goes in front of: the one under the mouse, or the next one when over its right half.
        private static ServiceViewModel? Before(DragEventArgs args, SectionViewModel section)
        {
            if (Container(args.OriginalSource as DependencyObject) is not { DataContext: ServiceViewModel over } item || !section.Services.Contains(over))
                return null;
            if (args.GetPosition(item).X < item.ActualWidth / 2)
                return over;
            var at = section.Services.IndexOf(over);
            return at + 1 < section.Services.Count ? section.Services[at + 1] : null;
        }

        private static void Mark(ServiceViewModel? svc)
        {
            if (_marked == svc)
                return;
            if (_marked != null)
                _marked.IsDropBefore = false;
            _marked = svc;
            if (svc != null)
                svc.IsDropBefore = true;
        }

        private static void Clear(SectionViewModel? section)
        {
            Mark(null);
            if (section != null)
                section.IsDropTarget = false;
            else
                foreach (var s in AllSections())
                    s.IsDropTarget = false;
        }

        private static IEnumerable<SectionViewModel> AllSections()
        {
            return Application.Current.Windows.OfType<Window>()
                .Select(w => w.DataContext).OfType<MainViewModel>()
                .SelectMany(m => m.Projects).SelectMany(p => p.Sections);
        }

        private static ListBoxItem? Container(DependencyObject? d)
        {
            while (d != null && d is not ListBoxItem)
                d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            return d as ListBoxItem;
        }

        private static ServiceViewModel? CardAt(DependencyObject? d)
        {
            return Container(d)?.DataContext as ServiceViewModel;
        }

        // Buttons, switches and the like on a card keep their own clicks.
        private static bool OnControl(DependencyObject? d)
        {
            while (d != null && d is not ListBoxItem)
            {
                if (d is ButtonBase or TextBoxBase)
                    return true;
                d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            }
            return false;
        }
    }
}
