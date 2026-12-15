using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using RpgPug.Core.Build;

namespace RpgPug.App.Converters;

public sealed class InverseBooleanConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is not true;
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => value is not true;
}

/// <summary>Visible when the value is a non-empty string / non-null object.</summary>
public sealed class NotEmptyToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is null || value is string { Length: 0 } ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Visible when the value is null or an empty string (the opposite of <see cref="NotEmptyToVisibilityConverter"/>).</summary>
public sealed class EmptyToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is null || value is string { Length: 0 } ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Collapsed when true, visible when false.</summary>
public sealed class InverseBoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is true ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class LogLevelToBrushConverter : IValueConverter
{
    private static readonly Brush Info = Frozen("#1F2937");
    private static readonly Brush Tool = Frozen("#6B7280");
    private static readonly Brush Warning = Frozen("#B45309");
    private static readonly Brush Error = Frozen("#B91C1C");
    private static readonly Brush Success = Frozen("#15803D");

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value switch
    {
        BuildLogLevel.Tool => Tool,
        BuildLogLevel.Warning => Warning,
        BuildLogLevel.Error => Error,
        BuildLogLevel.Success => Success,
        _ => Info,
    };

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();

    private static Brush Frozen(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }
}

/// <summary>"#RRGGBB" text → brush for the colour swatch; transparent if invalid.</summary>
public sealed class HexToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is string s && RpgPug.Core.Imaging.Rgb.TryParse(s, out var c))
            return new SolidColorBrush(Color.FromRgb(c.R, c.G, c.B));
        return Brushes.Transparent;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
