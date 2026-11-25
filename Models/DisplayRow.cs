using System.ComponentModel;
using System.Runtime.CompilerServices;
using DD_LogViewer.Services;

namespace DD_LogViewer.Models;

public abstract class DisplayRow
{
    public abstract bool IsGap { get; }
}

public sealed class LogLineRow : DisplayRow, INotifyPropertyChanged
{
    private int _activeSearchOccurrence = -1;
    private int _selectionStart = -1;
    private int _selectionLength;

    public override bool IsGap => false;
    public LogLine Line { get; init; } = null!;
    public bool IsContext { get; init; }
    public bool IsSearchHit { get; init; }

    /// <summary>
    /// 0-based index of the active search match occurrence within this line, or -1 if none.
    /// </summary>
    public int ActiveSearchOccurrence
    {
        get => _activeSearchOccurrence;
        set
        {
            if (_activeSearchOccurrence == value) return;
            _activeSearchOccurrence = value;
            OnPropertyChanged();
        }
    }

    public int SelectionStart
    {
        get => _selectionStart;
        set
        {
            if (_selectionStart == value) return;
            _selectionStart = value;
            OnPropertyChanged();
        }
    }

    public int SelectionLength
    {
        get => _selectionLength;
        set
        {
            if (_selectionLength == value) return;
            _selectionLength = value;
            OnPropertyChanged();
        }
    }

    public void SetSelection(int start, int length)
    {
        if (length <= 0)
        {
            start = -1;
            length = 0;
        }
        bool changed = _selectionStart != start || _selectionLength != length;
        _selectionStart = start;
        _selectionLength = length;
        if (changed)
        {
            OnPropertyChanged(nameof(SelectionStart));
            OnPropertyChanged(nameof(SelectionLength));
        }
    }

    public int LineNumber => Line.LineNumber;
    public string Timestamp => Line.Timestamp;
    public string Text => Line.Message.Length > 0 ? Line.Message : Line.RawText;
    public string Badge => Line.PrimaryBadge;
    public string BadgeColorHex => Line.PrimaryColorHex;
    public bool HasBadge => !string.IsNullOrEmpty(Line.PrimaryBadge);
    public LogSeverity Severity => Line.Severity;

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class GapRow : DisplayRow
{
    public override bool IsGap => true;
    public int StartIndex { get; init; }
    public int EndIndex { get; init; }
    public int HiddenCount => EndIndex - StartIndex + 1;
    public bool HasBlockAbove { get; init; }
    public bool HasBlockBelow { get; init; }

    public int StartLineNumber => StartIndex + 1;
    public int EndLineNumber => EndIndex + 1;

    public string SummaryText => HiddenCount == 1
        ? Loc.F("GapOne", StartLineNumber)
        : Loc.F("GapMany", HiddenCount, StartLineNumber, EndLineNumber);

    public string ExpandDownLabel => $"↓ +{Math.Min(10, HiddenCount)}";
    public string ExpandUpLabel => $"↑ +{Math.Min(10, HiddenCount)}";
    public string ExpandAllLabel => Loc.F("GapShowAll", HiddenCount);
}
