using System.Collections.Concurrent;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using DD_LogViewer.Models;

namespace DD_LogViewer.Converters;

public sealed class HexToBrushConverter : IValueConverter
{
    private static readonly ConcurrentDictionary<string, SolidColorBrush> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly SolidColorBrush Fallback = CreateFrozen(Color.FromRgb(139, 148, 158));

    private static SolidColorBrush CreateFrozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string hex || string.IsNullOrWhiteSpace(hex))
            return Fallback;

        return Cache.GetOrAdd(hex, static h =>
        {
            try
            {
                var c = (Color)ColorConverter.ConvertFromString(h);
                return CreateFrozen(c);
            }
            catch
            {
                return Fallback;
            }
        });
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => Binding.DoNothing;
}

public sealed class HexToTintBrushConverter : IValueConverter
{
    private static readonly ConcurrentDictionary<string, SolidColorBrush> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly SolidColorBrush Fallback = CreateFrozen(Color.FromArgb(40, 139, 148, 158));

    private static SolidColorBrush CreateFrozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string hex || string.IsNullOrWhiteSpace(hex))
            return Fallback;

        return Cache.GetOrAdd(hex, static h =>
        {
            try
            {
                var c = (Color)ColorConverter.ConvertFromString(h);
                return CreateFrozen(Color.FromArgb(42, c.R, c.G, c.B));
            }
            catch
            {
                return Fallback;
            }
        });
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => Binding.DoNothing;
}

public sealed class SeverityToForegroundConverter : IValueConverter
{
    private static readonly SolidColorBrush ErrorBrush = Freeze(Color.FromRgb(255, 123, 114));
    private static readonly SolidColorBrush WarnBrush = Freeze(Color.FromRgb(227, 179, 65));
    private static readonly SolidColorBrush SystemBrush = Freeze(Color.FromRgb(139, 148, 158));
    private static readonly SolidColorBrush NormalBrush = Freeze(Color.FromRgb(230, 237, 243));

    private static SolidColorBrush Freeze(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is LogSeverity sev)
        {
            return sev switch
            {
                LogSeverity.Error => ErrorBrush,
                LogSeverity.Warning => WarnBrush,
                LogSeverity.System => SystemBrush,
                _ => NormalBrush
            };
        }
        return NormalBrush;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => Binding.DoNothing;
}

public sealed class ContextToOpacityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is true ? 0.56 : 1.0;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => Binding.DoNothing;
}

public sealed class BoolToVisibilityConverter : IValueConverter
{
    public bool Invert { get; set; }

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        bool flag = value is true;
        if (Invert) flag = !flag;
        return flag ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => Binding.DoNothing;
}

public sealed class BoolToChevronConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is true ? "▾" : "▸";

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => Binding.DoNothing;
}

public sealed class DisplayRowTemplateSelector : DataTemplateSelector
{
    public DataTemplate? LogLineTemplate { get; set; }
    public DataTemplate? GapRowTemplate { get; set; }

    public override DataTemplate? SelectTemplate(object item, DependencyObject container)
    {
        return item switch
        {
            GapRow => GapRowTemplate,
            LogLineRow => LogLineTemplate,
            _ => base.SelectTemplate(item, container)
        };
    }
}
