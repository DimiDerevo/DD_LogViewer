using DD_LogViewer.Models;

namespace DD_LogViewer.Services;

/// <summary>
/// Builds a GitHub-diff-style list of visible log lines and collapsible/expandable GapRows.
/// Tracks user-expanded ranges so users can click "↑ +10", "↓ +10", or "↕ Show all" on any gap.
/// </summary>
public sealed class ContextExpander
{
    private readonly List<(int Start, int End)> _manualRanges = new();

    public bool HasManualExpansions => _manualRanges.Count > 0;

    public void Reset() => _manualRanges.Clear();

    public void ExpandDown(GapRow gap, int step = 10)
    {
        int start = gap.StartIndex;
        int end = Math.Min(gap.EndIndex, gap.StartIndex + step - 1);
        AddRange(start, end);
    }

    public void ExpandUp(GapRow gap, int step = 10)
    {
        int end = gap.EndIndex;
        int start = Math.Max(gap.StartIndex, gap.EndIndex - step + 1);
        AddRange(start, end);
    }

    public void ExpandAll(GapRow gap)
    {
        AddRange(gap.StartIndex, gap.EndIndex);
    }

    public void ExpandAroundLine(int lineIndex, int radius, int totalLines)
    {
        if (totalLines <= 0) return;
        int start = Math.Max(0, lineIndex - radius);
        int end = Math.Min(totalLines - 1, lineIndex + radius);
        AddRange(start, end);
    }

    private void AddRange(int start, int end)
    {
        if (start > end) return;
        _manualRanges.Add((start, end));
        MergeRanges(_manualRanges);
    }

    public List<DisplayRow> BuildDisplayRows(
        IReadOnlyList<LogLine> allLines,
        IReadOnlyList<int> matchedIndices,
        HashSet<int> searchHits,
        int defaultContextRadius)
    {
        int total = allLines.Count;
        var rows = new List<DisplayRow>();
        if (total == 0)
            return rows;

        if (matchedIndices.Count == 0)
        {
            // Nothing matched: show a single gap row if there are lines so user can still inspect if desired
            if (_manualRanges.Count == 0)
                return rows;
        }

        // Fast boolean arrays for O(N) scan (for 200k lines this is only 200 KB and takes < 2 ms)
        var isMatched = new bool[total];
        var isVisible = new bool[total];

        for (int i = 0; i < matchedIndices.Count; i++)
        {
            int idx = matchedIndices[i];
            if (idx < 0 || idx >= total) continue;
            isMatched[idx] = true;

            int from = Math.Max(0, idx - defaultContextRadius);
            int to = Math.Min(total - 1, idx + defaultContextRadius);
            for (int k = from; k <= to; k++)
                isVisible[k] = true;
        }

        for (int r = 0; r < _manualRanges.Count; r++)
        {
            var (s, e) = _manualRanges[r];
            int from = Math.Max(0, s);
            int to = Math.Min(total - 1, e);
            for (int k = from; k <= to; k++)
                isVisible[k] = true;
        }

        int pos = 0;
        bool hasSeenVisible = false;

        while (pos < total)
        {
            if (isVisible[pos])
            {
                rows.Add(new LogLineRow
                {
                    Line = allLines[pos],
                    IsContext = !isMatched[pos],
                    IsSearchHit = searchHits.Contains(pos)
                });
                hasSeenVisible = true;
                pos++;
            }
            else
            {
                int gapStart = pos;
                while (pos < total && !isVisible[pos])
                    pos++;
                int gapEnd = pos - 1;
                bool hasBlockBelow = pos < total;

                rows.Add(new GapRow
                {
                    StartIndex = gapStart,
                    EndIndex = gapEnd,
                    HasBlockAbove = hasSeenVisible,
                    HasBlockBelow = hasBlockBelow
                });
            }
        }

        return rows;
    }

    private static void MergeRanges(List<(int Start, int End)> ranges)
    {
        if (ranges.Count <= 1) return;
        ranges.Sort((a, b) => a.Start.CompareTo(b.Start));
        int write = 0;
        for (int i = 1; i < ranges.Count; i++)
        {
            if (ranges[i].Start <= ranges[write].End + 1)
            {
                ranges[write] = (ranges[write].Start, Math.Max(ranges[write].End, ranges[i].End));
            }
            else
            {
                write++;
                ranges[write] = ranges[i];
            }
        }
        if (write + 1 < ranges.Count)
            ranges.RemoveRange(write + 1, ranges.Count - write - 1);
    }
}
