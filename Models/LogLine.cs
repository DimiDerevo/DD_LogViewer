namespace DD_LogViewer.Models;

public enum LogSeverity
{
    Normal,
    Warning,
    Error,
    System
}

public enum RptBlockKind
{
    None,
    HeaderAndDlc,
    LoadedAddons,
    ModsList,
    HardwareAndInit,
    EmptySeparator
}

public sealed class LogLine
{
    public int Index { get; init; }
    public int LineNumber => Index + 1;
    public string Timestamp { get; init; } = string.Empty;
    public string RawText { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
    public string? DetectedModTag { get; init; }
    public string? DetectedSubTag { get; init; }
    public LogSeverity Severity { get; init; } = LogSeverity.Normal;
    public RptBlockKind BlockKind { get; init; } = RptBlockKind.None;
    public bool IsContinuation { get; init; }

    // Populated by FilterEngine
    public List<string> MatchedFilterIds { get; } = new();
    public string PrimaryBadge { get; set; } = string.Empty;
    public string PrimaryColorHex { get; set; } = "#8B949E";
    public bool IsUncategorized { get; set; }
    public bool IsExcluded { get; set; }
}
