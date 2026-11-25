using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace DD_LogViewer.Models;

public enum FilterGroup
{
    System,
    Mod,
    Custom,
    Uncategorized
}

public sealed class FilterRule : INotifyPropertyChanged
{
    private string _name = string.Empty;
    private string _pattern = string.Empty;
    private bool _isRegex;
    private bool _ignoreCase = true;
    private bool _isExclude;
    private string _colorHex = "#58A6FF";
    private bool _isEnabled = true;
    private bool _isExpanded;
    private int _matchCount;
    private Regex? _compiledRegex;
    private string? _compiledPatternKey;

    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>
    /// Optional parent filter ID for nested filters inside any category (System, Mod, or Custom).
    /// </summary>
    public string? ParentId { get; set; }

    public string Name
    {
        get => _name;
        set { _name = value; OnPropertyChanged(); }
    }

    public FilterGroup Group { get; set; } = FilterGroup.Custom;

    public string Pattern
    {
        get => _pattern;
        set { _pattern = value; _compiledRegex = null; OnPropertyChanged(); }
    }

    public bool IsRegex
    {
        get => _isRegex;
        set { _isRegex = value; _compiledRegex = null; OnPropertyChanged(); }
    }

    public bool IgnoreCase
    {
        get => _ignoreCase;
        set { _ignoreCase = value; _compiledRegex = null; OnPropertyChanged(); }
    }

    public bool IsExclude
    {
        get => _isExclude;
        set { _isExclude = value; OnPropertyChanged(); }
    }

    public string ColorHex
    {
        get => _colorHex;
        set { _colorHex = value; OnPropertyChanged(); }
    }

    public bool IsEnabled
    {
        get => _isEnabled;
        set { _isEnabled = value; OnPropertyChanged(); }
    }

    [JsonIgnore]
    public bool IsExpanded
    {
        get => _isExpanded;
        set { _isExpanded = value; OnPropertyChanged(); }
    }

    [JsonIgnore]
    public int MatchCount
    {
        get => _matchCount;
        set { _matchCount = value; OnPropertyChanged(); }
    }

    [JsonIgnore]
    public string? ModTagKey { get; set; }

    [JsonIgnore]
    public string? SubTagKey { get; set; }

    [JsonIgnore]
    public RptBlockKind? BlockKindFilter { get; set; }

    [JsonIgnore]
    public ObservableCollection<FilterRule> Children { get; } = new();

    [JsonIgnore]
    public bool HasChildren => Children.Count > 0;

    [JsonIgnore]
    public bool IsEditable => Group == FilterGroup.Custom;

    [JsonIgnore]
    public bool CanAddChild => Group != FilterGroup.Uncategorized && !IsExclude;

    [JsonIgnore]
    public string ModeBadge => IsExclude ? "EXCL" : (IsRegex ? "REGEX" : "TEXT");

    public void NotifyChildrenChanged() => OnPropertyChanged(nameof(HasChildren));

    public bool MatchesOwnCondition(LogLine line)
    {
        if (Group == FilterGroup.Uncategorized)
            return line.IsUncategorized;

        if (BlockKindFilter.HasValue)
            return line.BlockKind == BlockKindFilter.Value;

        if (Group == FilterGroup.Mod && !string.IsNullOrEmpty(ModTagKey))
        {
            if (!string.Equals(line.DetectedModTag, ModTagKey, StringComparison.OrdinalIgnoreCase))
                return false;

            if (!string.IsNullOrEmpty(SubTagKey))
                return string.Equals(line.DetectedSubTag, SubTagKey, StringComparison.OrdinalIgnoreCase);

            return true;
        }

        if (string.IsNullOrEmpty(Pattern))
            return false;

        if (!IsRegex)
        {
            var comparison = IgnoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            return line.RawText.Contains(Pattern, comparison);
        }

        var regex = GetCompiledRegex();
        return regex is not null && regex.IsMatch(line.RawText);
    }

    public Regex? GetCompiledRegex()
    {
        var key = $"{Pattern}\0{IgnoreCase}";
        if (_compiledRegex is not null && _compiledPatternKey == key)
            return _compiledRegex;

        try
        {
            var options = RegexOptions.Compiled | RegexOptions.CultureInvariant;
            if (IgnoreCase)
                options |= RegexOptions.IgnoreCase;
            _compiledRegex = new Regex(Pattern, options, TimeSpan.FromMilliseconds(250));
            _compiledPatternKey = key;
        }
        catch
        {
            _compiledRegex = null;
            _compiledPatternKey = key;
        }

        return _compiledRegex;
    }

    public FilterRule Clone() => new()
    {
        Id = Id,
        ParentId = ParentId,
        Name = Name,
        Group = Group,
        Pattern = Pattern,
        IsRegex = IsRegex,
        IgnoreCase = IgnoreCase,
        IsExclude = IsExclude,
        ColorHex = ColorHex,
        IsEnabled = IsEnabled,
        ModTagKey = ModTagKey,
        SubTagKey = SubTagKey,
        BlockKindFilter = BlockKindFilter
    };

    public IEnumerable<FilterRule> EnumerateSelfAndDescendants()
    {
        yield return this;
        foreach (var child in Children)
        {
            foreach (var d in child.EnumerateSelfAndDescendants())
                yield return d;
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
