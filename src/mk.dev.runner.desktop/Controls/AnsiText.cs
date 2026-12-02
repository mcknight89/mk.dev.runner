using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using mk.dev.runner.core.Logs;

namespace mk.dev.runner.desktop.Controls
{
    public static class AnsiText
    {
        public static readonly DependencyProperty LineProperty = DependencyProperty.RegisterAttached(
            "Line", typeof(LogLine), typeof(AnsiText), new PropertyMetadata(default(LogLine), OnChanged));

        public static readonly DependencyProperty HighlightProperty = DependencyProperty.RegisterAttached(
            "Highlight", typeof(string), typeof(AnsiText), new PropertyMetadata(null, OnChanged));

        public static readonly DependencyProperty SelectionProperty = DependencyProperty.RegisterAttached(
            "Selection", typeof(LogSelection), typeof(AnsiText),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.Inherits, OnChanged));

        private static readonly SolidColorBrush TimeBrush = Palette.Brush(0x52525b);
        private static readonly SolidColorBrush MatchBrush = Palette.Brush("#8a6d1a");
        private static readonly SolidColorBrush SelectedBrush = Palette.Brush("#264f78");
        private static readonly SolidColorBrush LinkBrush = Palette.Brush("#60a5fa");

        public static LogLine GetLine(DependencyObject d)
        {
            return (LogLine)d.GetValue(LineProperty);
        }

        public static void SetLine(DependencyObject d, LogLine v)
        {
            d.SetValue(LineProperty, v);
        }

        public static string? GetHighlight(DependencyObject d)
        {
            return (string?)d.GetValue(HighlightProperty);
        }

        public static void SetHighlight(DependencyObject d, string? v)
        {
            d.SetValue(HighlightProperty, v);
        }

        public static LogSelection? GetSelection(DependencyObject d)
        {
            return (LogSelection?)d.GetValue(SelectionProperty);
        }

        public static void SetSelection(DependencyObject d, LogSelection? v)
        {
            d.SetValue(SelectionProperty, v);
        }

        public static bool IsLineText(DependencyObject d)
        {
            return d is TextBlock && DependencyPropertyHelper.GetValueSource(d, LineProperty).BaseValueSource != BaseValueSource.Default;
        }

        // What the line shows, as plain text: the time, then the text without colour codes.
        public static string Display(LogLine line)
        {
            return line.Text == null ? "" : Prefix(line) + string.Concat(Ansi.Parse(line.Text).Select(s => s.Text));
        }

        private static string Prefix(LogLine line)
        {
            return line.Time != default ? line.Time.ToString("HH:mm:ss ") : "";
        }

        private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (!IsLineText(d))
                return;
            var tb = (TextBlock)d;
            var line = GetLine(tb);
            tb.Inlines.Clear();
            if (line.Text == null)
                return;

            var prefix = Prefix(line);
            var segments = new List<Ansi.Segment>();
            if (prefix.Length > 0)
                segments.Add(new Ansi.Segment(prefix, null, null, false, true));
            segments.AddRange(Ansi.Parse(line.Text));
            var shift = prefix.Length;
            var plain = string.Concat(segments.Skip(shift > 0 ? 1 : 0).Select(s => s.Text));

            var matches = Matches(plain, GetHighlight(tb)).Select(m => (start: m.start + shift, end: m.end + shift)).ToList();
            var links = LogLinks.Find(plain).Select(l => (start: l.Start + shift, end: l.End + shift, link: l)).ToList();
            var selected = GetSelection(tb)?.On(line.Seq, shift + plain.Length);

            var cuts = new SortedSet<int>();
            foreach (var (start, end) in matches)
                cuts.UnionWith([start, end]);
            foreach (var (start, end, _) in links)
                cuts.UnionWith([start, end]);
            if (selected is { } s)
                cuts.UnionWith([s.start, s.end]);

            Hyperlink? open = null;
            var at = 0;
            foreach (var seg in segments)
            {
                var points = cuts.Where(c => c > at && c < at + seg.Text.Length).Prepend(at).Append(at + seg.Text.Length).ToList();
                for (var i = 0; i < points.Count - 1; i++)
                {
                    var from = points[i];
                    var run = MakeRun(seg.Text[(from - at)..(points[i + 1] - at)], seg,
                        matched: matches.Any(m => from >= m.start && from < m.end),
                        isSelected: selected is { } sel && from >= sel.start && from < sel.end);
                    var link = links.FirstOrDefault(l => from >= l.start && from < l.end).link;
                    if (link == null)
                    {
                        open = null;
                        tb.Inlines.Add(run);
                        continue;
                    }
                    if (open?.Tag as LogLink != link)
                    {
                        open = MakeLink(link);
                        tb.Inlines.Add(open);
                    }
                    open.Inlines.Add(run);
                }
                at += seg.Text.Length;
            }
        }

        // The click is handled by LogListBox, which owns the mouse so text can be dragged over.
        private static Hyperlink MakeLink(LogLink link)
        {
            return new Hyperlink
            {
                Tag = link,
                Foreground = LinkBrush,
                Cursor = System.Windows.Input.Cursors.Hand,
                ToolTip = $"Open {link.Url}",
            };
        }

        private static Run MakeRun(string text, Ansi.Segment seg, bool matched, bool isSelected)
        {
            var run = new Run(text);
            if (seg.Fg is { } fg)
                run.Foreground = Palette.Brush(fg);
            if (seg.Bg is { } bg)
                run.Background = Palette.Brush(bg);
            if (seg.Bold)
                run.FontWeight = FontWeights.SemiBold;
            if (seg.Dim && seg.Fg == null)
                run.Foreground = TimeBrush;
            if (matched)
                run.Background = MatchBrush;
            if (isSelected)
                run.Background = SelectedBrush;
            return run;
        }

        private static List<(int start, int end)> Matches(string plain, string? term)
        {
            var found = new List<(int, int)>();
            if (string.IsNullOrEmpty(term))
                return found;
            var i = 0;
            while ((i = plain.IndexOf(term, i, StringComparison.OrdinalIgnoreCase)) >= 0)
            {
                found.Add((i, i + term.Length));
                i += term.Length;
            }
            return found;
        }
    }
}
