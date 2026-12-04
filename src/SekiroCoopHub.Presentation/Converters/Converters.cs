using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using SekiroCoopHub.ViewModels;

namespace SekiroCoopHub.Presentation.Converters;

public sealed class StatusToneToBrushConverter : IValueConverter
{
    private static readonly Dictionary<StatusTone, Color> Palette = new()
    {
        [StatusTone.Neutral] = Color.FromRgb(0x8A, 0x8F, 0x98),
        [StatusTone.Success] = Color.FromRgb(0x7F, 0xB0, 0x8A),
        [StatusTone.Warning] = Color.FromRgb(0xD9, 0xA4, 0x41),
        [StatusTone.Error] = Color.FromRgb(0xD9, 0x6C, 0x6C),
        [StatusTone.Working] = Color.FromRgb(0xC9, 0xA2, 0x27)
    };

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var tone = value is StatusTone t ? t : StatusTone.Neutral;
        var color = Palette.TryGetValue(tone, out var found) ? found : Palette[StatusTone.Neutral];
        if (string.Equals(parameter as string, "soft", StringComparison.OrdinalIgnoreCase))
        {
            color = Color.FromArgb(34, color.R, color.G, color.B);
        }

        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class InverseBooleanToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is true ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class BooleanToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is true ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class StringToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        string.IsNullOrWhiteSpace(value as string) ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class CountToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var count = value is int i ? i : 0;
        var visible = count > 0;
        if (string.Equals(parameter as string, "invert", StringComparison.OrdinalIgnoreCase))
        {
            visible = !visible;
        }

        return visible ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class LevelToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var color = (value as string) switch
        {
            "ERROR" or "CRIT" => Color.FromRgb(0xD9, 0x6C, 0x6C),
            "WARN" => Color.FromRgb(0xD9, 0xA4, 0x41),
            "DEBUG" => Color.FromRgb(0x7F, 0xA6, 0xC9),
            "INFO" => Color.FromRgb(0x8F, 0xBF, 0x9A),
            _ => Color.FromRgb(0x8A, 0x8F, 0x98)
        };
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class NavWidthConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is true ? 84d : 244d;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class NotNullToBoolConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is not null;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class BoolToOnlineTextConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value is true ? "غیرفعال کردن آنلاین" : "فعال کردن آنلاین";
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class BoolToOnlinePlayersTextConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value is true
            ? "حالت آنلاین فعال است - برای شروع باید میزبانی کنید یا بپیوندید"
            : "حالت آفلاین فعال است - فقط اجرا مستقیم";
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class BoolToOnlineBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var ok = value is true;
        var brush = new SolidColorBrush(ok
            ? Color.FromRgb(0x7F, 0xB0, 0x8A)
            : Color.FromRgb(0x5A, 0x60, 0x69));
        brush.Freeze();
        return brush;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}
