using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DD_LogViewer.Models;
using DD_LogViewer.Services;

namespace DD_LogViewer.Views;

public sealed record ParentFilterOption(string? Id, string Label);

public partial class FilterEditorDialog : Window
{
    private static readonly string[] Palette =
    {
        "#58A6FF", "#3FB950", "#D2A8FF", "#FFA657",
        "#F85149", "#E3B341", "#39C5CF", "#F778BA",
        "#79C0FF", "#56D364", "#FF7B72", "#C9D1D9"
    };

    private readonly IReadOnlyList<LogLine> _previewLines;
    private readonly bool _isInitialized;
    public FilterRule ResultRule { get; private set; }

    public FilterEditorDialog(
        FilterRule? existing,
        IReadOnlyList<LogLine> previewLines,
        IReadOnlyList<ParentFilterOption> parentOptions)
    {
        _previewLines = previewLines;
        InitializeComponent();

        ResultRule = existing is not null
            ? existing.Clone()
            : new FilterRule
            {
                Group = FilterGroup.Custom,
                ColorHex = Palette[0],
                IgnoreCase = true,
                IsEnabled = true
            };

        ParentCombo.Items.Clear();
        ParentCombo.Items.Add(new ComboBoxItem
        {
            Content = Loc.T("DlgRootOption"),
            Tag = null
        });

        ComboBoxItem? selectedParentItem = (ComboBoxItem)ParentCombo.Items[0];
        foreach (var opt in parentOptions)
        {
            if (string.Equals(opt.Id, ResultRule.Id, StringComparison.OrdinalIgnoreCase))
                continue;

            var item = new ComboBoxItem
            {
                Content = opt.Label,
                Tag = opt.Id
            };
            ParentCombo.Items.Add(item);

            if (!string.IsNullOrEmpty(ResultRule.ParentId) &&
                string.Equals(opt.Id, ResultRule.ParentId, StringComparison.OrdinalIgnoreCase))
            {
                selectedParentItem = item;
            }
        }
        ParentCombo.SelectedItem = selectedParentItem;

        NameBox.Text = ResultRule.Name;
        PatternBox.Text = ResultRule.Pattern;
        RegexCheck.IsChecked = ResultRule.IsRegex;
        IgnoreCaseCheck.IsChecked = ResultRule.IgnoreCase;
        ExcludeCheck.IsChecked = ResultRule.IsExclude;
        ColorHexBox.Text = ResultRule.ColorHex;

        BuildSwatches();
        _isInitialized = true;
        UpdatePreview();

        Loaded += (_, _) =>
        {
            if (string.IsNullOrEmpty(NameBox.Text))
                NameBox.Focus();
            else
                PatternBox.Focus();
        };
    }

    private string? SelectedParentId =>
        (ParentCombo.SelectedItem as ComboBoxItem)?.Tag as string;

    private void BuildSwatches()
    {
        ColorSwatches.Children.Clear();
        foreach (var hex in Palette)
        {
            var btn = new Button
            {
                Width = 24,
                Height = 24,
                Margin = new Thickness(0, 0, 6, 4),
                Padding = new Thickness(0),
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(48, 54, 61)),
                Tag = hex,
                ToolTip = hex
            };
            btn.Click += (_, _) => ColorHexBox.Text = hex;
            ColorSwatches.Children.Add(btn);
        }
    }

    private void OnInputChanged(object sender, RoutedEventArgs e) => UpdatePreview();
    private void ParentCombo_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdatePreview();

    private void UpdatePreview()
    {
        if (!_isInitialized || ErrorText is null || PatternBox is null || LiveMatchText is null)
            return;

        ErrorText.Text = string.Empty;
        var pattern = PatternBox.Text;
        if (string.IsNullOrEmpty(pattern))
        {
            LiveMatchText.Text = string.Empty;
            return;
        }

        string? parentId = SelectedParentId;
        bool isRegex = RegexCheck.IsChecked == true;
        bool ignoreCase = IgnoreCaseCheck.IsChecked == true;

        if (isRegex)
        {
            try
            {
                var opts = RegexOptions.CultureInvariant | (ignoreCase ? RegexOptions.IgnoreCase : RegexOptions.None);
                var rx = new Regex(pattern, opts, TimeSpan.FromMilliseconds(250));
                int count = 0;
                for (int i = 0; i < _previewLines.Count; i++)
                {
                    var line = _previewLines[i];
                    if (parentId is not null && !line.MatchedFilterIds.Contains(parentId))
                        continue;
                    if (rx.IsMatch(line.RawText))
                        count++;
                }
                LiveMatchText.Text = parentId is not null
                    ? Loc.F("DlgMatchCat", count)
                    : Loc.F("DlgMatchLog", count);
            }
            catch (Exception ex)
            {
                LiveMatchText.Text = Loc.T("DlgRegexErr");
                ErrorText.Text = ex.Message;
            }
        }
        else
        {
            var cmp = ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            int count = 0;
            for (int i = 0; i < _previewLines.Count; i++)
            {
                var line = _previewLines[i];
                if (parentId is not null && !line.MatchedFilterIds.Contains(parentId))
                    continue;
                if (line.RawText.Contains(pattern, cmp))
                    count++;
            }
            LiveMatchText.Text = parentId is not null
                ? Loc.F("DlgMatchCat", count)
                : Loc.F("DlgMatchLog", count);
        }
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var name = NameBox.Text.Trim();
        var pattern = PatternBox.Text;

        if (string.IsNullOrWhiteSpace(name))
        {
            ErrorText.Text = Loc.T("DlgErrNoName");
            NameBox.Focus();
            return;
        }

        if (string.IsNullOrEmpty(pattern))
        {
            ErrorText.Text = Loc.T("DlgErrNoPattern");
            PatternBox.Focus();
            return;
        }

        if (RegexCheck.IsChecked == true)
        {
            try
            {
                _ = new Regex(pattern, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(250));
            }
            catch (Exception ex)
            {
                ErrorText.Text = Loc.F("DlgErrBadRegex", ex.Message);
                return;
            }
        }

        var hex = ColorHexBox.Text.Trim();
        try
        {
            _ = (Color)ColorConverter.ConvertFromString(hex);
        }
        catch
        {
            hex = Palette[0];
        }

        ResultRule.ParentId = SelectedParentId;
        ResultRule.Name = name;
        ResultRule.Pattern = pattern;
        ResultRule.IsRegex = RegexCheck.IsChecked == true;
        ResultRule.IgnoreCase = IgnoreCaseCheck.IsChecked == true;
        ResultRule.IsExclude = ExcludeCheck.IsChecked == true;
        ResultRule.ColorHex = hex;
        ResultRule.Group = FilterGroup.Custom;

        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }
}
