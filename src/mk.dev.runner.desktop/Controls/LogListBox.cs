using System.Collections.Specialized;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using mk.dev.runner.core.Logs;
using mk.helpers;

namespace mk.dev.runner.desktop.Controls
{
    // Text is selected by dragging across lines, like a terminal, rather than by picking whole rows.
    // The list owns the mouse for that, so it also opens links on a plain click.
    public sealed class LogListBox : ListBox
    {
        private ScrollViewer? _sv;
        private Panel? _panel;
        private bool _stick = true;
        private LogSelection? _selection;
        private bool _dragging;
        private LogLink? _downLink;
        private readonly DispatcherTimer _edgeScroll;

        public LogListBox()
        {
            SelectionMode = SelectionMode.Single;
            IsSynchronizedWithCurrentItem = false;
            Loaded += (_, _) =>
            {
                _sv = FindChild<ScrollViewer>(this);
                if (_sv != null)
                    _sv.ScrollChanged += OnScrollChanged;
                ScrollToEnd();
            };
            _edgeScroll = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
            _edgeScroll.Tick += (_, _) => ScrollAtEdge();
            ContextMenu = new ContextMenu
            {
                Items =
                {
                    new MenuItem { Header = "Copy", Command = new ViewModels.Command(CopySelection), InputGestureText = "Ctrl+C" },
                    new MenuItem { Header = "Select all", Command = new ViewModels.Command(SelectAllText), InputGestureText = "Ctrl+A" },
                    new MenuItem { Header = "Copy the whole log", Command = new ViewModels.Command(CopyAll) },
                },
            };
        }

        private LogSelection? TextSelection
        {
            get => _selection;
            set
            {
                if (_selection == value)
                    return;
                _selection = value;
                AnsiText.SetSelection(this, value);
            }
        }

        public void CopyAll()
        {
            var text = AllText();
            if (text.Length > 0)
                Clipboard.SetText(text);
        }

        public string AllText()
        {
            var sb = new StringBuilder();
            foreach (var l in Items.OfType<LogLine>())
                sb.AppendLine(l.Text.StripAnsi());
            return sb.ToString();
        }

        public void ScrollToEnd()
        {
            _stick = true;
            Dispatcher.BeginInvoke(() => _sv?.ScrollToEnd(), DispatcherPriority.Background);
        }

        private void OnScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            if (_sv == null)
                return;
            if (e.ExtentHeightChange == 0)
                _stick = _sv.VerticalOffset >= _sv.ScrollableHeight - 0.5;
            else if (_stick)
                _sv.ScrollToEnd();
        }

        protected override void OnItemsChanged(NotifyCollectionChangedEventArgs e)
        {
            base.OnItemsChanged(e);
            if (e.Action == NotifyCollectionChangedAction.Reset)
            {
                _stick = true;
                TextSelection = null;
            }
            if (_stick)
                ScrollToEnd();
        }

        protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            if (Ancestor<ScrollBar>(e.OriginalSource as DependencyObject) != null)
            {
                base.OnPreviewMouseLeftButtonDown(e);
                return;
            }
            e.Handled = true;
            Focus();
            SelectedItem = null;
            _downLink = null;
            var p = e.GetPosition(this);
            if (HitLine(p) is not { } hit)
            {
                TextSelection = null;
                return;
            }
            if (e.ClickCount == 2)
            {
                TextSelection = WordAt(hit.line, hit.col);
                return;
            }
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) && TextSelection != null)
                TextSelection = TextSelection with { CaretSeq = hit.line.Seq, CaretCol = hit.col };
            else
            {
                TextSelection = new LogSelection(hit.line.Seq, hit.col, hit.line.Seq, hit.col);
                _downLink = LinkAt(hit.text, TranslatePoint(p, hit.text));
            }
            _dragging = CaptureMouse();
        }

        protected override void OnPreviewMouseMove(MouseEventArgs e)
        {
            base.OnPreviewMouseMove(e);
            if (!_dragging)
                return;
            var p = e.GetPosition(this);
            MoveCaret(p);
            var outside = p.Y < 0 || p.Y > ActualHeight;
            if (outside && !_edgeScroll.IsEnabled)
                _edgeScroll.Start();
        }

        protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (!_dragging)
            {
                base.OnPreviewMouseLeftButtonUp(e);
                return;
            }
            e.Handled = true;
            EndDrag();
            if (_downLink is { } link && TextSelection is not { IsEmpty: false })
            {
                TextSelection = null;
                Shell.Open(link.Url);
            }
            _downLink = null;
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            base.OnLostMouseCapture(e);
            _dragging = false;
            _edgeScroll.Stop();
        }

        private void EndDrag()
        {
            _dragging = false;
            _edgeScroll.Stop();
            ReleaseMouseCapture();
        }

        private void ScrollAtEdge()
        {
            if (!_dragging || _sv == null)
            {
                _edgeScroll.Stop();
                return;
            }
            var p = Mouse.GetPosition(this);
            if (p.Y < 0)
                _sv.LineUp();
            else if (p.Y > ActualHeight)
                _sv.LineDown();
            else
            {
                _edgeScroll.Stop();
                return;
            }
            _sv.UpdateLayout();
            MoveCaret(p);
        }

        private void MoveCaret(Point p)
        {
            if (TextSelection != null && HitLine(p) is { } hit)
                TextSelection = TextSelection with { CaretSeq = hit.line.Seq, CaretCol = hit.col };
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            var ctrl = Keyboard.Modifiers == ModifierKeys.Control;
            if (ctrl && e.Key == Key.C)
                CopySelection();
            else if (ctrl && e.Key == Key.A)
                SelectAllText();
            else if (e.Key == Key.Escape && TextSelection != null)
                TextSelection = null;
            else
            {
                base.OnPreviewKeyDown(e);
                return;
            }
            e.Handled = true;
        }

        private void SelectAllText()
        {
            var lines = Items.OfType<LogLine>().ToList();
            if (lines.Count == 0)
                return;
            TextSelection = new LogSelection(lines[0].Seq, 0, lines[^1].Seq, AnsiText.Display(lines[^1]).Length);
        }

        private void CopySelection()
        {
            var text = SelectedText();
            if (text.Length > 0)
                Clipboard.SetText(text);
        }

        private string SelectedText()
        {
            if (TextSelection is not { IsEmpty: false } s)
                return "";
            var parts = new List<string>();
            foreach (var l in Items.OfType<LogLine>())
            {
                if (l.Seq < s.StartSeq || l.Seq > s.EndSeq)
                    continue;
                var shown = AnsiText.Display(l);
                parts.Add(s.On(l.Seq, shown.Length) is { } r ? shown[r.start..r.end] : "");
            }
            return string.Join(Environment.NewLine, parts);
        }

        private static LogSelection WordAt(LogLine line, int col)
        {
            var shown = AnsiText.Display(line);
            var start = Math.Min(col, shown.Length);
            var end = start;
            while (start > 0 && !char.IsWhiteSpace(shown[start - 1]))
                start--;
            while (end < shown.Length && !char.IsWhiteSpace(shown[end]))
                end++;
            return new LogSelection(line.Seq, start, line.Seq, end);
        }

        // The line under a point. Above or below the shown lines, the nearest line's start or end.
        private (LogLine line, int col, TextBlock text)? HitLine(Point p)
        {
            _panel ??= FindChild<VirtualizingStackPanel>(this);
            if (_panel == null)
                return null;
            var rows = new List<(ListBoxItem item, Rect bounds)>();
            foreach (var item in _panel.Children.OfType<ListBoxItem>())
            {
                if (!item.IsVisible || item.DataContext is not LogLine)
                    continue;
                rows.Add((item, item.TransformToAncestor(this).TransformBounds(new Rect(item.RenderSize))));
            }
            if (rows.Count == 0)
                return null;
            rows.Sort((a, b) => a.bounds.Top.CompareTo(b.bounds.Top));
            var row = rows.FirstOrDefault(r => p.Y >= r.bounds.Top && p.Y < r.bounds.Bottom);
            if (row.item == null)
            {
                var first = rows.Where(r => r.bounds.Bottom > 0).DefaultIfEmpty(rows[0]).First();
                var last = rows.Where(r => r.bounds.Top < ActualHeight).DefaultIfEmpty(rows[^1]).Last();
                row = p.Y < first.bounds.Bottom ? first : last;
                var edge = FindChild<TextBlock>(row.item, AnsiText.IsLineText);
                if (edge == null)
                    return null;
                var line = (LogLine)row.item.DataContext;
                return (line, p.Y < first.bounds.Bottom ? 0 : AnsiText.Display(line).Length, edge);
            }
            var tb = FindChild<TextBlock>(row.item, AnsiText.IsLineText);
            if (tb == null)
                return null;
            return ((LogLine)row.item.DataContext, ColAt(tb, TranslatePoint(p, tb)), tb);
        }

        private static int ColAt(TextBlock tb, Point p)
        {
            if (p.X <= 0)
                return 0;
            var pos = tb.GetPositionFromPoint(p, snapToText: true);
            if (pos == null)
                return 0;
            var col = 0;
            foreach (var run in Runs(tb.Inlines))
            {
                if (pos.CompareTo(run.ContentEnd) >= 0)
                {
                    col += run.Text.Length;
                    continue;
                }
                if (pos.CompareTo(run.ContentStart) > 0)
                    col += run.ContentStart.GetOffsetToPosition(pos);
                break;
            }
            return col;
        }

        private static IEnumerable<Run> Runs(InlineCollection inlines)
        {
            foreach (var inline in inlines)
            {
                if (inline is Run run)
                    yield return run;
                else if (inline is Span span)
                    foreach (var inner in Runs(span.Inlines))
                        yield return inner;
            }
        }

        private static LogLink? LinkAt(TextBlock tb, Point p)
        {
            var pos = tb.GetPositionFromPoint(p, snapToText: false);
            for (var o = pos?.Parent as TextElement; o != null; o = o.Parent as TextElement)
                if (o is Hyperlink { Tag: LogLink link })
                    return link;
            return null;
        }

        private static T? Ancestor<T>(DependencyObject? d) where T : DependencyObject
        {
            while (d != null)
            {
                if (d is T found)
                    return found;
                d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            }
            return null;
        }

        private static T? FindChild<T>(DependencyObject d, Func<T, bool>? match = null) where T : DependencyObject
        {
            if (d is T t && (match == null || match(t)))
                return t;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
                if (FindChild(VisualTreeHelper.GetChild(d, i), match) is { } found)
                    return found;
            return null;
        }
    }
}
