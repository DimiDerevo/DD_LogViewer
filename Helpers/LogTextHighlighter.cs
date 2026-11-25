using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace DD_LogViewer.Helpers;

/// <summary>
/// Fast inline renderer for TextBlock supporting both search match highlighting
/// and continuous editor-style multi-line character selection.
/// </summary>
public static class LogTextHighlighter
{
    private static readonly SolidColorBrush HitBgBrush = Freeze(Color.FromRgb(235, 179, 32));      // Amber-yellow
    private static readonly SolidColorBrush CurrentHitBgBrush = Freeze(Color.FromRgb(255, 123, 0)); // Vivid orange
    private static readonly SolidColorBrush HitFgBrush = Freeze(Color.FromRgb(13, 17, 23));        // High-contrast ink
    private static readonly SolidColorBrush SelBgBrush = Freeze(Color.FromRgb(38, 79, 120));       // VS Code selection blue
    private static readonly SolidColorBrush SelFgBrush = Freeze(Color.FromRgb(240, 246, 252));     // Bright white on selection

    private static Regex? _cachedRegex;
    private static string? _cachedRegexKey;

    private static SolidColorBrush Freeze(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    public static readonly DependencyProperty TextProperty = DependencyProperty.RegisterAttached(
        "Text", typeof(string), typeof(LogTextHighlighter),
        new PropertyMetadata(string.Empty, OnRenderPropertyChanged));

    public static readonly DependencyProperty SearchQueryProperty = DependencyProperty.RegisterAttached(
        "SearchQuery", typeof(string), typeof(LogTextHighlighter),
        new PropertyMetadata(string.Empty, OnRenderPropertyChanged));

    public static readonly DependencyProperty IsRegexProperty = DependencyProperty.RegisterAttached(
        "IsRegex", typeof(bool), typeof(LogTextHighlighter),
        new PropertyMetadata(false, OnRenderPropertyChanged));

    public static readonly DependencyProperty IgnoreCaseProperty = DependencyProperty.RegisterAttached(
        "IgnoreCase", typeof(bool), typeof(LogTextHighlighter),
        new PropertyMetadata(true, OnRenderPropertyChanged));

    public static readonly DependencyProperty ActiveOccurrenceIndexProperty = DependencyProperty.RegisterAttached(
        "ActiveOccurrenceIndex", typeof(int), typeof(LogTextHighlighter),
        new PropertyMetadata(-1, OnRenderPropertyChanged));

    public static readonly DependencyProperty SelectionStartProperty = DependencyProperty.RegisterAttached(
        "SelectionStart", typeof(int), typeof(LogTextHighlighter),
        new PropertyMetadata(-1, OnRenderPropertyChanged));

    public static readonly DependencyProperty SelectionLengthProperty = DependencyProperty.RegisterAttached(
        "SelectionLength", typeof(int), typeof(LogTextHighlighter),
        new PropertyMetadata(0, OnRenderPropertyChanged));

    public static string GetText(DependencyObject obj) => (string)obj.GetValue(TextProperty);
    public static void SetText(DependencyObject obj, string value) => obj.SetValue(TextProperty, value);

    public static string GetSearchQuery(DependencyObject obj) => (string)obj.GetValue(SearchQueryProperty);
    public static void SetSearchQuery(DependencyObject obj, string value) => obj.SetValue(SearchQueryProperty, value);

    public static bool GetIsRegex(DependencyObject obj) => (bool)obj.GetValue(IsRegexProperty);
    public static void SetIsRegex(DependencyObject obj, bool value) => obj.SetValue(IsRegexProperty, value);

    public static bool GetIgnoreCase(DependencyObject obj) => (bool)obj.GetValue(IgnoreCaseProperty);
    public static void SetIgnoreCase(DependencyObject obj, bool value) => obj.SetValue(IgnoreCaseProperty, value);

    public static int GetActiveOccurrenceIndex(DependencyObject obj) => (int)obj.GetValue(ActiveOccurrenceIndexProperty);
    public static void SetActiveOccurrenceIndex(DependencyObject obj, int value) => obj.SetValue(ActiveOccurrenceIndexProperty, value);

    public static int GetSelectionStart(DependencyObject obj) => (int)obj.GetValue(SelectionStartProperty);
    public static void SetSelectionStart(DependencyObject obj, int value) => obj.SetValue(SelectionStartProperty, value);

    public static int GetSelectionLength(DependencyObject obj) => (int)obj.GetValue(SelectionLengthProperty);
    public static void SetSelectionLength(DependencyObject obj, int value) => obj.SetValue(SelectionLengthProperty, value);

    private static void OnRenderPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBlock tb)
            return;

        string text = GetText(tb) ?? string.Empty;
        string query = GetSearchQuery(tb) ?? string.Empty;
        int selStart = GetSelectionStart(tb);
        int selLen = GetSelectionLength(tb);

        bool hasSelection = selStart >= 0 && selLen > 0 && selStart < text.Length;
        int selEnd = hasSelection ? Math.Min(text.Length, selStart + selLen) : -1;

        if (string.IsNullOrEmpty(text))
        {
            tb.Inlines.Clear();
            tb.Text = string.Empty;
            return;
        }

        List<(int Start, int Length)>? searchSpans = null;
        if (!string.IsNullOrEmpty(query))
        {
            var found = FindMatchSpans(text, query, GetIsRegex(tb), GetIgnoreCase(tb));
            if (found.Count > 0)
                searchSpans = found;
        }

        if (!hasSelection && searchSpans is null)
        {
            tb.Inlines.Clear();
            tb.Text = text;
            return;
        }

        // Collect all split boundaries so selection and search highlights compose cleanly
        var cuts = new SortedSet<int> { 0, text.Length };
        if (hasSelection)
        {
            cuts.Add(selStart);
            cuts.Add(selEnd);
        }
        if (searchSpans is not null)
        {
            for (int i = 0; i < searchSpans.Count; i++)
            {
                int s = searchSpans[i].Start;
                int end = Math.Min(text.Length, s + searchSpans[i].Length);
                if (end > s)
                {
                    cuts.Add(s);
                    cuts.Add(end);
                }
            }
        }

        int activeOcc = GetActiveOccurrenceIndex(tb);
        var points = cuts.ToArray();
        tb.Inlines.Clear();

        for (int p = 0; p < points.Length - 1; p++)
        {
            int segStart = points[p];
            int segEnd = points[p + 1];
            if (segEnd <= segStart) continue;

            bool inSel = hasSelection && segStart >= selStart && segEnd <= selEnd;
            int hitIdx = -1;
            if (searchSpans is not null)
            {
                for (int i = 0; i < searchSpans.Count; i++)
                {
                    int hs = searchSpans[i].Start;
                    int he = hs + searchSpans[i].Length;
                    if (segStart >= hs && segEnd <= he)
                    {
                        hitIdx = i;
                        break;
                    }
                }
            }

            var run = new Run(text.Substring(segStart, segEnd - segStart));
            if (hitIdx >= 0)
            {
                run.Background = hitIdx == activeOcc ? CurrentHitBgBrush : HitBgBrush;
                run.Foreground = HitFgBrush;
                run.FontWeight = FontWeights.Bold;
            }
            else if (inSel)
            {
                run.Background = SelBgBrush;
                run.Foreground = SelFgBrush;
            }

            tb.Inlines.Add(run);
        }
    }

    /// <summary>
    /// Accurately maps a mouse Point (in TextBlock local coordinates) to a character index [0..text.Length],
    /// supporting both single-line and wrapped TextBlocks.
    /// </summary>
    public static int HitTestCharIndex(TextBlock tb, Point localPoint)
    {
        string text = GetText(tb) ?? string.Empty;
        if (text.Length == 0)
            return 0;

        if (localPoint.X <= 0 && localPoint.Y <= 0)
            return 0;

        // Walk TextPointers across the TextBlock's rendered inlines (exact even with WordWrap & Cyrillic)
        var ptr = tb.ContentStart;
        int charIndex = 0;
        int bestIndex = text.Length;
        double bestDist = double.MaxValue;

        while (ptr is not null && charIndex < text.Length)
        {
            if (ptr.GetPointerContext(LogicalDirection.Forward) == TextPointerContext.Text)
            {
                string runText = ptr.GetTextInRun(LogicalDirection.Forward);
                for (int i = 0; i < runText.Length && charIndex < text.Length; i++)
                {
                    var charPtr = ptr.GetPositionAtOffset(i, LogicalDirection.Forward);
                    if (charPtr is null) break;

                    Rect r = charPtr.GetCharacterRect(LogicalDirection.Forward);
                    if (r.IsEmpty)
                    {
                        charIndex++;
                        continue;
                    }

                    // Check if point is on this visual line
                    double dy = localPoint.Y < r.Top
                        ? r.Top - localPoint.Y
                        : (localPoint.Y > r.Bottom ? localPoint.Y - r.Bottom : 0);

                    // Left edge of character vs right edge (mid-char snap like standard editors)
                    double midX = r.Left + r.Width * 0.5;
                    double dx = Math.Abs(localPoint.X - r.Left);
                    double dist = dy * 1000.0 + dx;

                    if (dist < bestDist)
                    {
                        bestDist = dist;
                        bestIndex = localPoint.X >= midX ? charIndex + 1 : charIndex;
                    }

                    // Also check end-of-line position for the last character on this visual line
                    double endDx = Math.Abs(localPoint.X - r.Right);
                    double endDist = dy * 1000.0 + endDx;
                    if (endDist < bestDist)
                    {
                        bestDist = endDist;
                        bestIndex = charIndex + 1;
                    }

                    charIndex++;
                }

                ptr = ptr.GetPositionAtOffset(runText.Length, LogicalDirection.Forward);
            }
            else
            {
                ptr = ptr.GetNextContextPosition(LogicalDirection.Forward);
            }
        }

        return Math.Clamp(bestIndex, 0, text.Length);
    }

    public static List<(int Start, int Length)> FindMatchSpans(string text, string query, bool isRegex, bool ignoreCase)
    {
        var spans = new List<(int, int)>();
        const int maxSpansPerLine = 64;

        if (isRegex)
        {
            var rx = GetCachedRegex(query, ignoreCase);
            if (rx is null) return spans;

            try
            {
                foreach (Match m in rx.Matches(text))
                {
                    if (!m.Success || m.Length == 0) continue;
                    spans.Add((m.Index, m.Length));
                    if (spans.Count >= maxSpansPerLine) break;
                }
            }
            catch
            {
                // Regex timeout
            }
        }
        else
        {
            var cmp = ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            int idx = 0;
            while (idx < text.Length)
            {
                int found = text.IndexOf(query, idx, cmp);
                if (found < 0) break;
                spans.Add((found, query.Length));
                idx = found + query.Length;
                if (spans.Count >= maxSpansPerLine) break;
            }
        }

        return spans;
    }

    private static Regex? GetCachedRegex(string pattern, bool ignoreCase)
    {
        string key = $"{pattern}\0{ignoreCase}";
        if (_cachedRegex is not null && _cachedRegexKey == key)
            return _cachedRegex;

        try
        {
            var opts = RegexOptions.Compiled | RegexOptions.CultureInvariant;
            if (ignoreCase) opts |= RegexOptions.IgnoreCase;
            _cachedRegex = new Regex(pattern, opts, TimeSpan.FromMilliseconds(150));
            _cachedRegexKey = key;
        }
        catch
        {
            _cachedRegex = null;
            _cachedRegexKey = key;
        }

        return _cachedRegex;
    }
}
