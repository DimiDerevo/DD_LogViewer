using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using DD_LogViewer.Helpers;
using DD_LogViewer.Models;
using DD_LogViewer.Services;
using DD_LogViewer.Views;
using Microsoft.Win32;

namespace DD_LogViewer;

public partial class MainWindow : Window
{
    public static readonly DependencyProperty ActiveSearchQueryProperty = DependencyProperty.Register(
        nameof(ActiveSearchQuery), typeof(string), typeof(MainWindow), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty ActiveSearchIsRegexProperty = DependencyProperty.Register(
        nameof(ActiveSearchIsRegex), typeof(bool), typeof(MainWindow), new PropertyMetadata(false));

    public static readonly DependencyProperty ActiveSearchIgnoreCaseProperty = DependencyProperty.Register(
        nameof(ActiveSearchIgnoreCase), typeof(bool), typeof(MainWindow), new PropertyMetadata(true));

    public static readonly DependencyProperty LogTextWrappingProperty = DependencyProperty.Register(
        nameof(LogTextWrapping), typeof(TextWrapping), typeof(MainWindow), new PropertyMetadata(TextWrapping.NoWrap));

    public static readonly DependencyProperty LogTextMaxWidthProperty = DependencyProperty.Register(
        nameof(LogTextMaxWidth), typeof(double), typeof(MainWindow), new PropertyMetadata(double.PositiveInfinity));

    public string ActiveSearchQuery
    {
        get => (string)GetValue(ActiveSearchQueryProperty);
        set => SetValue(ActiveSearchQueryProperty, value);
    }

    public bool ActiveSearchIsRegex
    {
        get => (bool)GetValue(ActiveSearchIsRegexProperty);
        set => SetValue(ActiveSearchIsRegexProperty, value);
    }

    public bool ActiveSearchIgnoreCase
    {
        get => (bool)GetValue(ActiveSearchIgnoreCaseProperty);
        set => SetValue(ActiveSearchIgnoreCaseProperty, value);
    }

    public TextWrapping LogTextWrapping
    {
        get => (TextWrapping)GetValue(LogTextWrappingProperty);
        set => SetValue(LogTextWrappingProperty, value);
    }

    public double LogTextMaxWidth
    {
        get => (double)GetValue(LogTextMaxWidthProperty);
        set => SetValue(LogTextMaxWidthProperty, value);
    }

    private readonly AppSettings _settings;
    private readonly ContextExpander _contextExpander = new();
    private readonly DispatcherTimer _searchDebounceTimer;
    private readonly DispatcherTimer _liveFollowTimer;
    private readonly DispatcherTimer _dragScrollTimer;

    private readonly ObservableCollection<FilterRule> _systemFilters = new();
    private readonly ObservableCollection<FilterRule> _modFilters = new();
    private readonly ObservableCollection<FilterRule> _filteredModFilters = new();
    private readonly List<FilterRule> _allCustomFilters = new();
    private readonly ObservableCollection<FilterRule> _topLevelCustomFilters = new();
    private readonly FilterRule _uncategorizedFilter;

    private List<LogLine> _allLines = new();
    private List<DisplayRow> _displayRows = new();
    private List<(int RowIndex, int OccurrenceIndex)> _searchHitOccurrences = new();
    private int _currentSearchHitCursor = -1;

    // Continuous editor-style text selection state
    private bool _isDraggingSelection;
    private (int Row, int Char) _selAnchor = (-1, 0);
    private (int Row, int Char) _selCaret = (-1, 0);
    private int _prevSelMinRow = -1;
    private int _prevSelMaxRow = -1;
    private double _dragScrollVelocity;

    private string? _currentFilePath;
    private long _lastFileLength = -1;
    private long _lastLoadElapsedMs;
    private DateTime _lastFileWriteUtc = DateTime.MinValue;
    private int _defaultContextRadius;
    private string _wrapMode = "Off";
    private int _wrapCharLimit = 120;
    private double _measuredMonoCharWidth;
    private bool _suppressRecentComboEvent;
    private bool _isUiReady;
    private LogLineRow? _activeSearchHitRow;

    public MainWindow()
    {
        _settings = FilterStorage.Load();
        Loc.Instance.Language = _settings.Language;

        InitializeComponent();

        _defaultContextRadius = _settings.DefaultContextRadius;
        _uncategorizedFilter = FilterEngine.CreateUncategorizedFilter();

        foreach (var sf in FilterEngine.CreateDefaultSystemFilters())
            _systemFilters.Add(sf);

        FilterEngine.UpdateLocalizedNames(_systemFilters, _uncategorizedFilter);

        foreach (var cf in _settings.CustomFilters)
            _allCustomFilters.Add(cf);

        SystemFiltersList.ItemsSource = _systemFilters;
        ModFiltersList.ItemsSource = _filteredModFilters;
        CustomFiltersList.ItemsSource = _topLevelCustomFilters;
        UncategorizedHolder.Content = _uncategorizedFilter;

        RebuildCustomFilterTree();
        SelectContextRadiusCombo(_defaultContextRadius);

        _wrapMode = string.IsNullOrWhiteSpace(_settings.WrapMode) ? "Off" : _settings.WrapMode;
        _wrapCharLimit = Math.Clamp(_settings.WrapCharLimit, 40, 500);
        WrapCharsBox.Text = _wrapCharLimit.ToString();
        SelectWrapModeCombo(_wrapMode);
        ApplyWrapSettings();
        _isUiReady = true;

        UpdateModsHeader();

        Loc.Instance.LanguageChanged += OnLanguageChanged;

        _searchDebounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
        _searchDebounceTimer.Tick += (_, _) =>
        {
            _searchDebounceTimer.Stop();
            RebuildView(preserveScroll: false);
        };

        _liveFollowTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
        _liveFollowTimer.Tick += LiveFollowTimer_Tick;

        _dragScrollTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
        _dragScrollTimer.Tick += DragScrollTimer_Tick;

        Loaded += MainWindow_Loaded;
        Closed += MainWindow_Closed;
    }

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        PopulateRecentRpts();

        var cliArgs = Environment.GetCommandLineArgs();
        if (cliArgs.Length > 1 && File.Exists(cliArgs[1]))
        {
            LoadFile(cliArgs[1]);
            return;
        }

        if (!string.IsNullOrWhiteSpace(_settings.LastOpenedFile) && File.Exists(_settings.LastOpenedFile))
        {
            LoadFile(_settings.LastOpenedFile);
            return;
        }

        var recent = FilterStorage.GetRecentRptFiles(_settings.ArmaRptDirectory, 1);
        if (recent.Count > 0)
            LoadFile(recent[0].FullName);
        else
            EmptyStatePanel.Visibility = Visibility.Visible;
    }

    private void MainWindow_Closed(object? sender, EventArgs e)
    {
        _liveFollowTimer.Stop();
        Loc.Instance.LanguageChanged -= OnLanguageChanged;
        SaveSettings();
    }

    private void OnLanguageChanged()
    {
        FilterEngine.UpdateLocalizedNames(_systemFilters, _uncategorizedFilter);
        UpdateModsHeader();
        UpdateFileStatusText();
        RebuildView(preserveScroll: true);
    }

    private void ToggleLanguage_Click(object sender, RoutedEventArgs e)
    {
        Loc.Instance.Language = Loc.Instance.Language == "ru" ? "en" : "ru";
        SaveSettings();
    }

    private void UpdateModsHeader()
    {
        ModsHeaderText.Text = $"{Loc.T("HdrMods")} ({_modFilters.Count})";
    }

    private void UpdateFileStatusText()
    {
        if (string.IsNullOrEmpty(_currentFilePath))
        {
            StatusFileText.Text = Loc.T("StatusNoFile");
        }
        else
        {
            var sizeMb = Math.Max(0, _lastFileLength) / (1024.0 * 1024.0);
            StatusFileText.Text = Loc.F("StatusFileLoaded", _currentFilePath, sizeMb, _lastLoadElapsedMs);
        }
    }

    private void SaveSettings()
    {
        _settings.CustomFilters = _allCustomFilters.ToList();
        _settings.DefaultContextRadius = _defaultContextRadius;
        _settings.Language = Loc.Instance.Language;
        _settings.WrapMode = _wrapMode;
        _settings.WrapCharLimit = _wrapCharLimit;
        _settings.LastOpenedFile = _currentFilePath;
        FilterStorage.Save(_settings);
    }

    private void RebuildCustomFilterTree()
    {
        var topLevel = FilterEngine.AttachNestedCustomFilters(_systemFilters, _modFilters, _allCustomFilters);
        _topLevelCustomFilters.Clear();
        foreach (var f in topLevel)
            _topLevelCustomFilters.Add(f);
        UpdateCustomEmptyHint();
    }

    private void PopulateRecentRpts()
    {
        _suppressRecentComboEvent = true;
        try
        {
            var files = FilterStorage.GetRecentRptFiles(_settings.ArmaRptDirectory, 25);
            RecentRptsCombo.Items.Clear();
            foreach (var f in files)
            {
                var sizeKb = f.Length / 1024.0;
                var sizeLabel = sizeKb >= 1024 ? $"{sizeKb / 1024.0:F1} MB" : $"{sizeKb:F0} KB";
                RecentRptsCombo.Items.Add(new ComboBoxItem
                {
                    Content = $"{f.Name}  ({sizeLabel})",
                    Tag = f.FullName
                });
            }
        }
        finally
        {
            _suppressRecentComboEvent = false;
        }
    }

    private void SelectContextRadiusCombo(int radius)
    {
        foreach (ComboBoxItem item in ContextRadiusCombo.Items)
        {
            if (int.TryParse(item.Tag?.ToString(), out int val) && val == radius)
            {
                ContextRadiusCombo.SelectedItem = item;
                return;
            }
        }
    }

    private void LoadFile(string filePath, bool preserveExpansions = false)
    {
        if (!File.Exists(filePath))
            return;

        var sw = Stopwatch.StartNew();
        try
        {
            var parsed = RptParser.ParseFile(filePath);
            var fi = new FileInfo(filePath);

            _currentFilePath = filePath;
            _lastFileLength = fi.Length;
            _lastFileWriteUtc = fi.LastWriteTimeUtc;
            _allLines = parsed.Lines;

            if (!preserveExpansions)
                _contextExpander.Reset();

            // Preserve enabled & expanded state for mods and their subtags
            var prevState = new Dictionary<string, (bool Enabled, bool Expanded)>(StringComparer.OrdinalIgnoreCase);
            foreach (var m in _modFilters.SelectMany(x => x.EnumerateSelfAndDescendants()))
                prevState[m.Id] = (m.IsEnabled, m.IsExpanded);

            _modFilters.Clear();
            foreach (var mf in FilterEngine.BuildModFilters(parsed.DiscoveredModTags, parsed.DiscoveredModSubTags))
            {
                foreach (var node in mf.EnumerateSelfAndDescendants())
                {
                    if (prevState.TryGetValue(node.Id, out var st))
                    {
                        node.IsEnabled = st.Enabled;
                        node.IsExpanded = st.Expanded;
                    }
                }
                _modFilters.Add(mf);
            }

            RebuildCustomFilterTree();
            UpdateModsHeader();
            RefreshModSidebarFilter();

            ClassifyAndRebuild(preserveScroll: preserveExpansions);

            sw.Stop();
            _lastLoadElapsedMs = sw.ElapsedMilliseconds;
            Title = $"DD_LogViewer — {Path.GetFileName(filePath)}";
            UpdateFileStatusText();
            EmptyStatePanel.Visibility = _allLines.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            SyncRecentComboSelection(filePath);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, Loc.F("ErrOpenBody", ex.Message), Loc.T("ErrOpenTitle"),
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void SyncRecentComboSelection(string filePath)
    {
        _suppressRecentComboEvent = true;
        try
        {
            foreach (ComboBoxItem item in RecentRptsCombo.Items)
            {
                if (string.Equals(item.Tag?.ToString(), filePath, StringComparison.OrdinalIgnoreCase))
                {
                    RecentRptsCombo.SelectedItem = item;
                    return;
                }
            }
            RecentRptsCombo.SelectedIndex = -1;
        }
        finally
        {
            _suppressRecentComboEvent = false;
        }
    }

    private void ClassifyAndRebuild(bool preserveScroll)
    {
        FilterEngine.ClassifyAll(_allLines, _systemFilters, _modFilters, _topLevelCustomFilters, _uncategorizedFilter);
        RebuildView(preserveScroll);
    }

    private void RebuildView(bool preserveScroll, int? anchorLineIndex = null)
    {
        var sw = Stopwatch.StartNew();

        double? savedVerticalOffset = null;
        if (preserveScroll && anchorLineIndex is null)
        {
            var sv = FindVisualChild<ScrollViewer>(LogListBox);
            if (sv is not null)
                savedVerticalOffset = sv.VerticalOffset;
        }

        string searchText = SearchBox.Text;
        bool searchRegex = SearchRegexToggle.IsChecked == true;
        bool searchIgnoreCase = SearchCaseToggle.IsChecked != true;
        bool filterBySearch = FilterBySearchToggle.IsChecked == true;

        ActiveSearchQuery = searchText;
        ActiveSearchIsRegex = searchRegex;
        ActiveSearchIgnoreCase = searchIgnoreCase;

        var (matchedIndices, searchHits) = FilterEngine.EvaluateVisibleMatches(
            _allLines, _systemFilters, _modFilters, _topLevelCustomFilters, _uncategorizedFilter,
            searchText, searchRegex, searchIgnoreCase, filterBySearch);

        _displayRows = _contextExpander.BuildDisplayRows(
            _allLines, matchedIndices, searchHits, _defaultContextRadius);

        _searchHitOccurrences.Clear();
        _activeSearchHitRow = null;
        ClearTextSelection();
        int shownLineCount = 0;
        int contextLineCount = 0;

        for (int i = 0; i < _displayRows.Count; i++)
        {
            if (_displayRows[i] is LogLineRow lr)
            {
                shownLineCount++;
                if (lr.IsContext) contextLineCount++;
                if (lr.IsSearchHit && !string.IsNullOrEmpty(searchText))
                {
                    int occCount = LogTextHighlighter.FindMatchSpans(lr.Text, searchText, searchRegex, searchIgnoreCase).Count;
                    if (occCount == 0) occCount = 1;
                    for (int occ = 0; occ < occCount; occ++)
                        _searchHitOccurrences.Add((i, occ));
                }
            }
        }

        _currentSearchHitCursor = _searchHitOccurrences.Count > 0 ? 0 : -1;
        if (_currentSearchHitCursor >= 0)
        {
            var (firstRowIdx, firstOccIdx) = _searchHitOccurrences[0];
            if (_displayRows[firstRowIdx] is LogLineRow firstHit)
            {
                firstHit.ActiveSearchOccurrence = firstOccIdx;
                _activeSearchHitRow = firstHit;
            }
        }
        LogListBox.ItemsSource = _displayRows;

        CollapseGapsButton.Visibility = _contextExpander.HasManualExpansions
            ? Visibility.Visible
            : Visibility.Collapsed;

        UpdateSearchCountText();

        sw.Stop();
        int hiddenCount = Math.Max(0, _allLines.Count - shownLineCount);
        StatusStatsText.Text = Loc.F("StatusStats", _allLines.Count, matchedIndices.Count, contextLineCount, hiddenCount, sw.ElapsedMilliseconds);

        if (anchorLineIndex.HasValue)
        {
            int targetRow = _displayRows.FindIndex(r => r is LogLineRow lr && lr.Line.Index == anchorLineIndex.Value);
            if (targetRow >= 0)
                LogListBox.ScrollIntoView(_displayRows[targetRow]);
        }
        else if (savedVerticalOffset.HasValue)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
            {
                var sv = FindVisualChild<ScrollViewer>(LogListBox);
                sv?.ScrollToVerticalOffset(savedVerticalOffset.Value);
            });
        }
    }

    private void UpdateSearchCountText()
    {
        if (string.IsNullOrWhiteSpace(SearchBox.Text))
            SearchCountText.Text = string.Empty;
        else if (_searchHitOccurrences.Count == 0)
            SearchCountText.Text = Loc.T("SearchZeroHits");
        else
            SearchCountText.Text = $"{_currentSearchHitCursor + 1} / {_searchHitOccurrences.Count}";
    }

    private void RefreshModSidebarFilter()
    {
        var query = ModFilterSearchBox?.Text?.Trim() ?? string.Empty;
        _filteredModFilters.Clear();
        foreach (var mf in _modFilters)
        {
            bool match = string.IsNullOrEmpty(query) ||
                         mf.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                         mf.Children.Any(c => c.Name.Contains(query, StringComparison.OrdinalIgnoreCase));
            if (match)
                _filteredModFilters.Add(mf);
        }
    }

    private void UpdateCustomEmptyHint()
    {
        EmptyCustomHint.Visibility = _allCustomFilters.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private IEnumerable<FilterRule> AllTreeRoots() =>
        _systemFilters.Concat(_modFilters).Concat(_topLevelCustomFilters);

    private List<ParentFilterOption> BuildParentFilterOptions()
    {
        var list = new List<ParentFilterOption>();
        void AddTree(FilterRule node, string prefix)
        {
            if (node.IsExclude || node.Group == FilterGroup.Uncategorized)
                return;
            list.Add(new ParentFilterOption(node.Id, prefix + node.Name));
            foreach (var c in node.Children)
                AddTree(c, prefix + "  ↳ ");
        }

        foreach (var sf in _systemFilters) AddTree(sf, Loc.T("PrefixSys"));
        foreach (var mf in _modFilters) AddTree(mf, Loc.T("PrefixMod"));
        foreach (var cf in _topLevelCustomFilters) AddTree(cf, Loc.T("PrefixCustom"));
        return list;
    }

    // ======================== FILE / TOOLBAR EVENTS ========================

    private void OpenFile_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = Loc.T("OpenDlgTitle"),
            Filter = "Arma 3 RPT logs (*.rpt)|*.rpt|Log files (*.log;*.txt)|*.log;*.txt|All files (*.*)|*.*",
            InitialDirectory = Directory.Exists(FilterStorage.DefaultArmaRptDirectory)
                ? FilterStorage.DefaultArmaRptDirectory
                : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
        };

        if (dlg.ShowDialog(this) == true)
            LoadFile(dlg.FileName);
    }

    private void OpenLatestRpt_Click(object sender, RoutedEventArgs e)
    {
        PopulateRecentRpts();
        var recent = FilterStorage.GetRecentRptFiles(_settings.ArmaRptDirectory, 1);
        if (recent.Count > 0)
            LoadFile(recent[0].FullName);
        else
            MessageBox.Show(this, Loc.F("InfoNoRpt", FilterStorage.DefaultArmaRptDirectory),
                "DD_LogViewer", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void RecentRptsCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressRecentComboEvent) return;
        if (RecentRptsCombo.SelectedItem is ComboBoxItem item && item.Tag is string path && File.Exists(path))
            LoadFile(path);
    }

    private void Reload_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrEmpty(_currentFilePath) && File.Exists(_currentFilePath))
            LoadFile(_currentFilePath, preserveExpansions: true);
    }

    private void AutoFollow_Changed(object sender, RoutedEventArgs e)
    {
        if (AutoFollowCheck.IsChecked == true)
            _liveFollowTimer.Start();
        else
            _liveFollowTimer.Stop();
    }

    private void LiveFollowTimer_Tick(object? sender, EventArgs e)
    {
        if (string.IsNullOrEmpty(_currentFilePath) || !File.Exists(_currentFilePath))
            return;

        try
        {
            var fi = new FileInfo(_currentFilePath);
            if (fi.Length != _lastFileLength || fi.LastWriteTimeUtc != _lastFileWriteUtc)
            {
                LoadFile(_currentFilePath, preserveExpansions: true);
                if (_displayRows.Count > 0)
                    LogListBox.ScrollIntoView(_displayRows[^1]);
            }
        }
        catch
        {
            // Ignore transient file lock
        }
    }

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0 && File.Exists(files[0]))
            LoadFile(files[0]);
    }

    // ======================== WORD WRAP CONTROLS ========================

    private void SelectWrapModeCombo(string mode)
    {
        foreach (ComboBoxItem item in WrapModeCombo.Items)
        {
            if (string.Equals(item.Tag?.ToString(), mode, StringComparison.OrdinalIgnoreCase))
            {
                WrapModeCombo.SelectedItem = item;
                return;
            }
        }
    }

    private void WrapMode_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_isUiReady) return;
        if (WrapModeCombo.SelectedItem is ComboBoxItem item && item.Tag is string mode)
        {
            _wrapMode = mode;
            ApplyWrapSettings();
            SaveSettings();
        }
    }

    private void WrapCharsBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_isUiReady) return;
        if (int.TryParse(WrapCharsBox.Text.Trim(), out int chars) && chars >= 20 && chars <= 1000)
        {
            _wrapCharLimit = chars;
            if (_wrapMode == "ByChars")
                ApplyWrapSettings();
        }
    }

    private void ApplyWrapSettings()
    {
        if (WrapCharsBox is null || LogListBox is null) return;

        WrapCharsBox.Visibility = _wrapMode == "ByChars" ? Visibility.Visible : Visibility.Collapsed;

        switch (_wrapMode)
        {
            case "FitWindow":
                LogTextWrapping = TextWrapping.Wrap;
                LogTextMaxWidth = double.PositiveInfinity;
                ScrollViewer.SetHorizontalScrollBarVisibility(LogListBox, ScrollBarVisibility.Disabled);
                break;

            case "ByChars":
                LogTextWrapping = TextWrapping.Wrap;
                LogTextMaxWidth = Math.Max(120, _wrapCharLimit * MeasureMonoCharWidth() + 6);
                ScrollViewer.SetHorizontalScrollBarVisibility(LogListBox, ScrollBarVisibility.Auto);
                break;

            default:
                LogTextWrapping = TextWrapping.NoWrap;
                LogTextMaxWidth = double.PositiveInfinity;
                ScrollViewer.SetHorizontalScrollBarVisibility(LogListBox, ScrollBarVisibility.Auto);
                break;
        }
    }

    private double MeasureMonoCharWidth()
    {
        if (_measuredMonoCharWidth > 0)
            return _measuredMonoCharWidth;

        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var ft = new FormattedText(
            "MMMMMMMMMM",
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Cascadia Mono, Consolas"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
            12.5,
            Brushes.White,
            dpi);

        _measuredMonoCharWidth = ft.Width / 10.0;
        if (_measuredMonoCharWidth <= 0) _measuredMonoCharWidth = 7.5;
        return _measuredMonoCharWidth;
    }

    // ======================== GITHUB CONTEXT EXPANSION ========================

    private void ContextRadius_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded) return;
        if (ContextRadiusCombo.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out int r))
        {
            _defaultContextRadius = r;
            RebuildView(preserveScroll: true);
        }
    }

    private void CollapseGaps_Click(object sender, RoutedEventArgs e)
    {
        _contextExpander.Reset();
        RebuildView(preserveScroll: true);
    }

    private void GapExpandDown_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: GapRow gap })
        {
            int anchor = gap.StartIndex;
            _contextExpander.ExpandDown(gap, 10);
            RebuildView(preserveScroll: true, anchorLineIndex: anchor);
        }
    }

    private void GapExpandUp_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: GapRow gap })
        {
            int anchor = Math.Max(gap.StartIndex, gap.EndIndex - 9);
            _contextExpander.ExpandUp(gap, 10);
            RebuildView(preserveScroll: true, anchorLineIndex: anchor);
        }
    }

    private void GapExpandAll_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: GapRow gap })
        {
            int anchor = gap.StartIndex;
            _contextExpander.ExpandAll(gap);
            RebuildView(preserveScroll: true, anchorLineIndex: anchor);
        }
    }

    // ======================== NESTED FILTER TREE EVENTS ========================

    private void ToggleExpand_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: FilterRule rule })
            rule.IsExpanded = !rule.IsExpanded;
    }

    private void FilterCheck_Click(object sender, RoutedEventArgs e)
    {
        if (sender is CheckBox { DataContext: FilterRule rule })
        {
            // Cascade parent toggle to all non-exclude children
            if (!rule.IsExclude && rule.Children.Count > 0)
            {
                foreach (var child in rule.EnumerateSelfAndDescendants().Skip(1))
                {
                    if (!child.IsExclude)
                        child.IsEnabled = rule.IsEnabled;
                }
            }

            if (rule.IsExclude)
                ClassifyAndRebuild(preserveScroll: false);
            else
                RebuildView(preserveScroll: false);
        }
    }

    private void SoloFilter_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: FilterRule target })
            return;

        // Disable all non-exclude filters across the tree
        foreach (var r in AllTreeRoots().SelectMany(x => x.EnumerateSelfAndDescendants()))
        {
            if (!r.IsExclude)
                r.IsEnabled = false;
        }
        _uncategorizedFilter.IsEnabled = false;

        // Enable target and its non-exclude descendants
        if (target.Id == _uncategorizedFilter.Id)
        {
            _uncategorizedFilter.IsEnabled = true;
        }
        else
        {
            foreach (var d in target.EnumerateSelfAndDescendants())
            {
                if (!d.IsExclude)
                    d.IsEnabled = true;
            }
        }

        _contextExpander.Reset();
        RebuildView(preserveScroll: false);
    }

    private void EnableAllFilters_Click(object sender, RoutedEventArgs e)
    {
        foreach (var r in AllTreeRoots().SelectMany(x => x.EnumerateSelfAndDescendants()))
        {
            if (!r.IsExclude)
                r.IsEnabled = true;
        }
        _uncategorizedFilter.IsEnabled = true;
        RebuildView(preserveScroll: false);
    }

    private void DisableAllFilters_Click(object sender, RoutedEventArgs e)
    {
        foreach (var r in AllTreeRoots().SelectMany(x => x.EnumerateSelfAndDescendants()))
        {
            if (!r.IsExclude)
                r.IsEnabled = false;
        }
        _uncategorizedFilter.IsEnabled = false;
        RebuildView(preserveScroll: false);
    }

    private void OnlyErrors_Click(object sender, RoutedEventArgs e)
    {
        var errRoot = _systemFilters.FirstOrDefault(f => f.Id == FilterEngine.SystemErrorsId);
        if (errRoot is null) return;

        foreach (var r in AllTreeRoots().SelectMany(x => x.EnumerateSelfAndDescendants()))
            if (!r.IsExclude) r.IsEnabled = false;
        _uncategorizedFilter.IsEnabled = false;

        foreach (var d in errRoot.EnumerateSelfAndDescendants())
            if (!d.IsExclude) d.IsEnabled = true;

        _contextExpander.Reset();
        RebuildView(preserveScroll: false);
    }

    private void EnableAllMods_Click(object sender, RoutedEventArgs e)
    {
        foreach (var m in _modFilters.SelectMany(x => x.EnumerateSelfAndDescendants()))
            if (!m.IsExclude) m.IsEnabled = true;
        RebuildView(preserveScroll: false);
    }

    private void DisableAllMods_Click(object sender, RoutedEventArgs e)
    {
        foreach (var m in _modFilters.SelectMany(x => x.EnumerateSelfAndDescendants()))
            if (!m.IsExclude) m.IsEnabled = false;
        RebuildView(preserveScroll: false);
    }

    private void ModFilterSearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        RefreshModSidebarFilter();
    }

    // ======================== CUSTOM & NESTED FILTERS CRUD ========================

    private void AddCustomFilter_Click(object sender, RoutedEventArgs e)
    {
        OpenCustomFilterDialog(existing: null, prefill: null);
    }

    private void AddChildFilter_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: FilterRule parent })
        {
            var prefill = new FilterRule
            {
                ParentId = parent.Id,
                Group = FilterGroup.Custom,
                ColorHex = parent.ColorHex,
                IgnoreCase = true,
                IsEnabled = true
            };
            OpenCustomFilterDialog(existing: null, prefill: prefill, expandParent: parent);
        }
    }

    private void EditCustomFilter_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: FilterRule rule })
            OpenCustomFilterDialog(existing: rule, prefill: null);
    }

    private void DeleteCustomFilter_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: FilterRule rule })
        {
            // Also detach or remove nested custom children
            var toRemove = new HashSet<string>(rule.EnumerateSelfAndDescendants().Select(x => x.Id), StringComparer.OrdinalIgnoreCase);
            _allCustomFilters.RemoveAll(f => toRemove.Contains(f.Id));
            RebuildCustomFilterTree();
            SaveSettings();
            ClassifyAndRebuild(preserveScroll: false);
        }
    }

    private void OpenCustomFilterDialog(FilterRule? existing, FilterRule? prefill, FilterRule? expandParent = null)
    {
        var options = BuildParentFilterOptions();
        var dlg = new FilterEditorDialog(existing ?? prefill, _allLines, options) { Owner = this };
        if (dlg.ShowDialog() != true)
            return;

        if (existing is not null)
        {
            existing.ParentId = dlg.ResultRule.ParentId;
            existing.Name = dlg.ResultRule.Name;
            existing.Pattern = dlg.ResultRule.Pattern;
            existing.IsRegex = dlg.ResultRule.IsRegex;
            existing.IgnoreCase = dlg.ResultRule.IgnoreCase;
            existing.IsExclude = dlg.ResultRule.IsExclude;
            existing.ColorHex = dlg.ResultRule.ColorHex;
        }
        else
        {
            _allCustomFilters.Add(dlg.ResultRule);
        }

        RebuildCustomFilterTree();

        if (expandParent is not null)
            expandParent.IsExpanded = true;
        else if (!string.IsNullOrEmpty(dlg.ResultRule.ParentId))
        {
            var p = AllTreeRoots()
                .SelectMany(x => x.EnumerateSelfAndDescendants())
                .FirstOrDefault(x => string.Equals(x.Id, dlg.ResultRule.ParentId, StringComparison.OrdinalIgnoreCase));
            if (p is not null) p.IsExpanded = true;
        }

        SaveSettings();
        ClassifyAndRebuild(preserveScroll: false);
    }

    // ======================== SEARCH EVENTS ========================

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        _searchDebounceTimer.Stop();
        _searchDebounceTimer.Start();
    }

    private void SearchBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            _searchDebounceTimer.Stop();
            RebuildView(preserveScroll: false);
            if (_searchHitOccurrences.Count > 0)
                JumpToSearchHit(0);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            SearchBox.Clear();
            e.Handled = true;
        }
    }

    private void SearchOption_Changed(object sender, RoutedEventArgs e) => RebuildView(preserveScroll: false);
    private void NextSearchHit_Click(object sender, RoutedEventArgs e) => MoveSearchHit(+1);
    private void PrevSearchHit_Click(object sender, RoutedEventArgs e) => MoveSearchHit(-1);

    private void ClearSearch_Click(object sender, RoutedEventArgs e)
    {
        SearchBox.Clear();
        RebuildView(preserveScroll: false);
    }

    private void MoveSearchHit(int delta)
    {
        if (_searchHitOccurrences.Count == 0) return;
        int next = (_currentSearchHitCursor + delta + _searchHitOccurrences.Count) % _searchHitOccurrences.Count;
        JumpToSearchHit(next);
    }

    private void JumpToSearchHit(int cursor)
    {
        if (cursor < 0 || cursor >= _searchHitOccurrences.Count) return;

        if (_activeSearchHitRow is not null)
            _activeSearchHitRow.ActiveSearchOccurrence = -1;

        _currentSearchHitCursor = cursor;
        var (rowIdx, occIdx) = _searchHitOccurrences[cursor];
        var item = _displayRows[rowIdx];

        if (item is LogLineRow lr)
        {
            lr.ActiveSearchOccurrence = occIdx;
            _activeSearchHitRow = lr;
        }

        LogListBox.SelectedItem = item;
        ScrollRowToCenter(rowIdx);
        UpdateSearchCountText();
    }

    private void ScrollRowToCenter(int rowIndex)
    {
        if (rowIndex < 0 || rowIndex >= _displayRows.Count) return;

        var item = _displayRows[rowIndex];
        LogListBox.ScrollIntoView(item);

        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            var sv = FindVisualChild<ScrollViewer>(LogListBox);
            if (sv is null) return;

            if (LogListBox.ItemContainerGenerator.ContainerFromIndex(rowIndex) is FrameworkElement container)
            {
                var top = container.TransformToAncestor(sv).Transform(new Point(0, 0)).Y;
                double desiredDelta = top - (sv.ViewportHeight / 2.0) + (container.ActualHeight / 2.0);
                double targetOffset = Math.Clamp(sv.VerticalOffset + desiredDelta, 0, sv.ScrollableHeight);
                sv.ScrollToVerticalOffset(targetOffset);
            }
        });
    }

    // ======================== EDITOR-STYLE MULTILINE SELECTION ========================

    private void LogListBox_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject src)
        {
            // Do not hijack clicks on GapRow buttons or scrollbars
            if (FindVisualAncestor<ButtonBase>(src) is not null ||
                FindVisualAncestor<ScrollBar>(src) is not null)
                return;
        }

        if (!TryHitTestLogPosition(e.GetPosition(LogListBox), out int rowIdx, out int charIdx))
            return;

        LogListBox.Focus();

        if (e.ClickCount == 3 && _displayRows[rowIdx] is LogLineRow tripleRow)
        {
            // Triple click selects entire line
            _selAnchor = (rowIdx, 0);
            _selCaret = (rowIdx, tripleRow.Text.Length);
            ApplyTextSelectionVisual();
            LogListBox.SelectedItem = tripleRow;
            e.Handled = true;
            return;
        }

        if (e.ClickCount == 2 && _displayRows[rowIdx] is LogLineRow doubleRow)
        {
            // Double click selects word under cursor
            var (ws, we) = FindWordBounds(doubleRow.Text, charIdx);
            _selAnchor = (rowIdx, ws);
            _selCaret = (rowIdx, we);
            ApplyTextSelectionVisual();
            LogListBox.SelectedItem = doubleRow;
            e.Handled = true;
            return;
        }

        if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0 && _selAnchor.Row >= 0 && _selAnchor.Row < _displayRows.Count)
        {
            _selCaret = (rowIdx, charIdx);
            ApplyTextSelectionVisual();
        }
        else
        {
            _selAnchor = (rowIdx, charIdx);
            _selCaret = (rowIdx, charIdx);
            ApplyTextSelectionVisual();
        }

        LogListBox.SelectedItem = _displayRows[rowIdx];
        _isDraggingSelection = true;
        LogListBox.CaptureMouse();
        e.Handled = true;
    }

    private void LogListBox_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (!_isDraggingSelection)
            return;

        var pos = e.GetPosition(LogListBox);

        // Auto-scroll when dragging past top or bottom edge
        if (pos.Y < 16)
        {
            _dragScrollVelocity = Math.Max(-40, (pos.Y - 16) * 0.8);
            if (!_dragScrollTimer.IsEnabled) _dragScrollTimer.Start();
        }
        else if (pos.Y > LogListBox.ActualHeight - 16)
        {
            _dragScrollVelocity = Math.Min(40, (pos.Y - (LogListBox.ActualHeight - 16)) * 0.8);
            if (!_dragScrollTimer.IsEnabled) _dragScrollTimer.Start();
        }
        else
        {
            _dragScrollVelocity = 0;
            _dragScrollTimer.Stop();
        }

        UpdateDragSelectionAt(pos);
    }

    private void LogListBox_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isDraggingSelection) return;
        EndDragSelection();
    }

    private void LogListBox_LostMouseCapture(object sender, MouseEventArgs e)
    {
        if (_isDraggingSelection)
            EndDragSelection();
    }

    private void EndDragSelection()
    {
        _isDraggingSelection = false;
        _dragScrollVelocity = 0;
        _dragScrollTimer.Stop();
        if (LogListBox.IsMouseCaptured)
            LogListBox.ReleaseMouseCapture();
    }

    private void DragScrollTimer_Tick(object? sender, EventArgs e)
    {
        if (!_isDraggingSelection || Math.Abs(_dragScrollVelocity) < 0.1)
        {
            _dragScrollTimer.Stop();
            return;
        }

        var sv = FindVisualChild<ScrollViewer>(LogListBox);
        if (sv is null) return;

        sv.ScrollToVerticalOffset(Math.Clamp(sv.VerticalOffset + _dragScrollVelocity, 0, sv.ScrollableHeight));
        UpdateDragSelectionAt(Mouse.GetPosition(LogListBox));
    }

    private void UpdateDragSelectionAt(Point listBoxPoint)
    {
        var clamped = new Point(
            listBoxPoint.X,
            Math.Clamp(listBoxPoint.Y, 4, Math.Max(4, LogListBox.ActualHeight - 4)));

        if (TryHitTestLogPosition(clamped, out int rowIdx, out int charIdx))
        {
            if (_selCaret.Row != rowIdx || _selCaret.Char != charIdx)
            {
                _selCaret = (rowIdx, charIdx);
                ApplyTextSelectionVisual();
            }
        }
    }

    private bool TryHitTestLogPosition(Point listBoxPoint, out int rowIndex, out int charIndex)
    {
        rowIndex = -1;
        charIndex = 0;

        if (_displayRows.Count == 0)
            return false;

        // First try direct visual hit test on a ListBoxItem
        ListBoxItem? hitItem = null;
        var hit = VisualTreeHelper.HitTest(LogListBox, listBoxPoint);
        if (hit?.VisualHit is DependencyObject d)
            hitItem = FindVisualAncestor<ListBoxItem>(d);

        // Fallback: find nearest realized ListBoxItem vertically
        if (hitItem is null)
        {
            double bestDy = double.MaxValue;
            for (int i = 0; i < _displayRows.Count; i++)
            {
                if (LogListBox.ItemContainerGenerator.ContainerFromIndex(i) is not ListBoxItem container)
                    continue;
                var topLeft = container.TransformToAncestor(LogListBox).Transform(new Point(0, 0));
                double dy = listBoxPoint.Y < topLeft.Y
                    ? topLeft.Y - listBoxPoint.Y
                    : (listBoxPoint.Y > topLeft.Y + container.ActualHeight
                        ? listBoxPoint.Y - (topLeft.Y + container.ActualHeight)
                        : 0);
                if (dy < bestDy)
                {
                    bestDy = dy;
                    hitItem = container;
                    if (dy == 0) break;
                }
            }
        }

        if (hitItem is null)
            return false;

        int idx = LogListBox.ItemContainerGenerator.IndexFromContainer(hitItem);
        if (idx < 0 || idx >= _displayRows.Count)
            return false;

        // If cursor is on a GapRow, snap to nearest LogLineRow in drag direction
        if (_displayRows[idx] is not LogLineRow)
        {
            int dir = idx >= _selAnchor.Row ? 1 : -1;
            int probe = idx + dir;
            while (probe >= 0 && probe < _displayRows.Count && _displayRows[probe] is not LogLineRow)
                probe += dir;
            if (probe < 0 || probe >= _displayRows.Count)
                return false;
            rowIndex = probe;
            charIndex = dir > 0 ? 0 : ((LogLineRow)_displayRows[probe]).Text.Length;
            return true;
        }

        rowIndex = idx;
        var tb = FindLogTextBlock(hitItem);
        if (tb is null)
        {
            charIndex = 0;
            return true;
        }

        var localPoint = LogListBox.TranslatePoint(listBoxPoint, tb);
        charIndex = LogTextHighlighter.HitTestCharIndex(tb, localPoint);
        return true;
    }

    private void ClearTextSelection()
    {
        if (_prevSelMinRow >= 0 && _prevSelMaxRow >= _prevSelMinRow)
        {
            int end = Math.Min(_prevSelMaxRow, _displayRows.Count - 1);
            for (int i = Math.Max(0, _prevSelMinRow); i <= end; i++)
            {
                if (_displayRows[i] is LogLineRow lr)
                    lr.SetSelection(-1, 0);
            }
        }
        _selAnchor = (-1, 0);
        _selCaret = (-1, 0);
        _prevSelMinRow = -1;
        _prevSelMaxRow = -1;
    }

    private bool HasNonEmptyTextSelection =>
        _selAnchor.Row >= 0 && _selCaret.Row >= 0 &&
        (_selAnchor.Row != _selCaret.Row || _selAnchor.Char != _selCaret.Char);

    private ((int Row, int Char) Start, (int Row, int Char) End) GetOrderedSelection()
    {
        if (_selAnchor.Row < _selCaret.Row ||
            (_selAnchor.Row == _selCaret.Row && _selAnchor.Char <= _selCaret.Char))
            return (_selAnchor, _selCaret);
        return (_selCaret, _selAnchor);
    }

    private void ApplyTextSelectionVisual()
    {
        int oldMin = _prevSelMinRow;
        int oldMax = _prevSelMaxRow;

        if (!HasNonEmptyTextSelection)
        {
            if (oldMin >= 0)
            {
                int end = Math.Min(oldMax, _displayRows.Count - 1);
                for (int i = Math.Max(0, oldMin); i <= end; i++)
                    if (_displayRows[i] is LogLineRow lr) lr.SetSelection(-1, 0);
            }
            _prevSelMinRow = -1;
            _prevSelMaxRow = -1;
            return;
        }

        var (start, endPos) = GetOrderedSelection();
        int newMin = Math.Clamp(start.Row, 0, _displayRows.Count - 1);
        int newMax = Math.Clamp(endPos.Row, 0, _displayRows.Count - 1);

        int clearMin = oldMin >= 0 ? Math.Min(oldMin, newMin) : newMin;
        int clearMax = oldMax >= 0 ? Math.Max(oldMax, newMax) : newMax;
        clearMax = Math.Min(clearMax, _displayRows.Count - 1);

        for (int i = Math.Max(0, clearMin); i <= clearMax; i++)
        {
            if (_displayRows[i] is not LogLineRow lr)
                continue;

            if (i < newMin || i > newMax)
            {
                lr.SetSelection(-1, 0);
            }
            else if (newMin == newMax)
            {
                int s = Math.Clamp(start.Char, 0, lr.Text.Length);
                int e = Math.Clamp(endPos.Char, 0, lr.Text.Length);
                lr.SetSelection(s, e - s);
            }
            else if (i == newMin)
            {
                int s = Math.Clamp(start.Char, 0, lr.Text.Length);
                lr.SetSelection(s, lr.Text.Length - s);
            }
            else if (i == newMax)
            {
                int e = Math.Clamp(endPos.Char, 0, lr.Text.Length);
                lr.SetSelection(0, e);
            }
            else
            {
                lr.SetSelection(0, lr.Text.Length);
            }
        }

        _prevSelMinRow = newMin;
        _prevSelMaxRow = newMax;
    }

    private string ExtractSelectedText()
    {
        if (!HasNonEmptyTextSelection)
            return string.Empty;

        var (start, endPos) = GetOrderedSelection();
        int minRow = Math.Clamp(start.Row, 0, _displayRows.Count - 1);
        int maxRow = Math.Clamp(endPos.Row, 0, _displayRows.Count - 1);

        var sb = new StringBuilder();
        bool first = true;
        for (int i = minRow; i <= maxRow; i++)
        {
            if (_displayRows[i] is not LogLineRow lr)
                continue;

            if (!first) sb.AppendLine();
            first = false;

            if (minRow == maxRow)
            {
                int s = Math.Clamp(start.Char, 0, lr.Text.Length);
                int e = Math.Clamp(endPos.Char, s, lr.Text.Length);
                sb.Append(lr.Text.AsSpan(s, e - s));
            }
            else if (i == minRow)
            {
                int s = Math.Clamp(start.Char, 0, lr.Text.Length);
                sb.Append(lr.Text.AsSpan(s));
            }
            else if (i == maxRow)
            {
                int e = Math.Clamp(endPos.Char, 0, lr.Text.Length);
                sb.Append(lr.Text.AsSpan(0, e));
            }
            else
            {
                sb.Append(lr.Text);
            }
        }

        return sb.ToString();
    }

    private static (int Start, int End) FindWordBounds(string text, int index)
    {
        if (string.IsNullOrEmpty(text)) return (0, 0);
        int pos = Math.Clamp(index, 0, text.Length - 1);
        static bool IsWordChar(char c) => char.IsLetterOrDigit(c) || c == '_';

        if (!IsWordChar(text[pos]))
            return (pos, pos + 1);

        int s = pos;
        while (s > 0 && IsWordChar(text[s - 1])) s--;
        int e = pos + 1;
        while (e < text.Length && IsWordChar(text[e])) e++;
        return (s, e);
    }

    private static TextBlock? FindLogTextBlock(DependencyObject parent)
    {
        int count = VisualTreeHelper.GetChildrenCount(parent);
        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is TextBlock tb && tb.Tag as string == "LogText")
                return tb;
            var nested = FindLogTextBlock(child);
            if (nested is not null)
                return nested;
        }
        return null;
    }

    // ======================== CONTEXT MENU & SHORTCUTS ========================

    private void CopySelectedLines_Click(object sender, RoutedEventArgs e)
    {
        if (HasNonEmptyTextSelection)
        {
            var selected = ExtractSelectedText();
            if (selected.Length > 0)
                Clipboard.SetText(selected);
            return;
        }

        if (LogListBox.SelectedItem is LogLineRow lr)
            Clipboard.SetText(lr.Line.RawText);
    }

    private void ExpandAroundSelected5_Click(object sender, RoutedEventArgs e) => ExpandAroundSelected(5);
    private void ExpandAroundSelected20_Click(object sender, RoutedEventArgs e) => ExpandAroundSelected(20);

    private void ExpandAroundSelected(int radius)
    {
        if (LogListBox.SelectedItem is LogLineRow lr)
        {
            _contextExpander.ExpandAroundLine(lr.Line.Index, radius, _allLines.Count);
            RebuildView(preserveScroll: true, anchorLineIndex: lr.Line.Index);
        }
    }

    private void CreateFilterFromLine_Click(object sender, RoutedEventArgs e) => CreateFilterFromSelectedLine(isExclude: false);
    private void CreateExcludeFromLine_Click(object sender, RoutedEventArgs e) => CreateFilterFromSelectedLine(isExclude: true);

    private void CreateFilterFromSelectedLine(bool isExclude)
    {
        if (LogListBox.SelectedItem is not LogLineRow lr)
            return;

        string? suggestedParentId = !string.IsNullOrEmpty(lr.Line.DetectedModTag)
            ? $"mod_{lr.Line.DetectedModTag.ToLowerInvariant()}"
            : null;

        string suggestedPattern = lr.Line.Message.Trim();
        if (suggestedPattern.Length > 64)
            suggestedPattern = suggestedPattern[..64];

        string suggestedName = isExclude
            ? $"{Loc.T("PrefixHide")}{suggestedPattern[..Math.Min(20, suggestedPattern.Length)]}"
            : suggestedPattern[..Math.Min(24, suggestedPattern.Length)];

        var prefill = new FilterRule
        {
            ParentId = suggestedParentId,
            Name = suggestedName,
            Pattern = suggestedPattern,
            IsExclude = isExclude,
            IsRegex = false,
            IgnoreCase = true,
            ColorHex = isExclude ? "#FFA657" : "#3FB950",
            Group = FilterGroup.Custom
        };

        OpenCustomFilterDialog(existing: null, prefill: prefill);
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
        {
            SearchBox.Focus();
            SearchBox.SelectAll();
            e.Handled = true;
        }
        else if (e.Key == Key.O && Keyboard.Modifiers == ModifierKeys.Control)
        {
            OpenFile_Click(sender, e);
            e.Handled = true;
        }
        else if (e.Key == Key.F5)
        {
            Reload_Click(sender, e);
            e.Handled = true;
        }
        else if (e.Key == Key.F3)
        {
            MoveSearchHit(Keyboard.Modifiers == ModifierKeys.Shift ? -1 : +1);
            e.Handled = true;
        }
        else if (e.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control && LogListBox.IsKeyboardFocusWithin)
        {
            CopySelectedLines_Click(sender, e);
            e.Handled = true;
        }
        else if (e.Key == Key.A && Keyboard.Modifiers == ModifierKeys.Control && LogListBox.IsKeyboardFocusWithin)
        {
            int firstLog = _displayRows.FindIndex(r => r is LogLineRow);
            int lastLog = _displayRows.FindLastIndex(r => r is LogLineRow);
            if (firstLog >= 0 && lastLog >= firstLog)
            {
                _selAnchor = (firstLog, 0);
                _selCaret = (lastLog, ((LogLineRow)_displayRows[lastLog]).Text.Length);
                ApplyTextSelectionVisual();
                e.Handled = true;
            }
        }
    }

    private static T? FindVisualAncestor<T>(DependencyObject? child) where T : DependencyObject
    {
        var current = child;
        while (current is not null)
        {
            current = current is Visual || current is Visual3D
                ? VisualTreeHelper.GetParent(current)
                : LogicalTreeHelper.GetParent(current);

            if (current is T typed)
                return typed;
        }
        return null;
    }

    private static T? FindVisualChild<T>(DependencyObject parent) where T : DependencyObject
    {
        int count = VisualTreeHelper.GetChildrenCount(parent);
        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T typed) return typed;
            var nested = FindVisualChild<T>(child);
            if (nested is not null) return nested;
        }
        return null;
    }
}
