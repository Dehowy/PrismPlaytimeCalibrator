using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using PrismPlaytimeCalibrator.Core.Models;

namespace PrismPlaytimeCalibrator.App.Converters;

public sealed class InverseBoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is true ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is not Visibility.Visible;
}

public sealed class StringNotEmptyToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is string s && !string.IsNullOrWhiteSpace(s) ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class CalibrationModeToBoolConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is CalibrationMode mode && parameter is string paramStr &&
            Enum.TryParse<CalibrationMode>(paramStr, out var target))
        {
            return mode == target;
        }

        return false;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is true && parameter is string paramStr &&
            Enum.TryParse<CalibrationMode>(paramStr, out var target))
        {
            return target;
        }

        return Binding.DoNothing;
    }
}

public sealed class DeltaToBrushConverter : IValueConverter
{
    private static readonly SolidColorBrush PositiveBrush = CreateFrozen("#16A34A");
    private static readonly SolidColorBrush NegativeBrush = CreateFrozen("#DC2626");
    private static readonly SolidColorBrush NeutralBrush = CreateFrozen("#64748B");

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is long delta)
        {
            if (delta > 0) return PositiveBrush;
            if (delta < 0) return NegativeBrush;
        }

        return NeutralBrush;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();

    private static SolidColorBrush CreateFrozen(string hex)
    {
        var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
        brush.Freeze();
        return brush;
    }
}

public sealed class KeyTypeToBackgroundConverter : IValueConverter
{
    private static readonly SolidColorBrush ModernBg = CreateFrozen("#DBEAFE");
    private static readonly SolidColorBrush MidBg = CreateFrozen("#E0E7FF");
    private static readonly SolidColorBrush LegacyBg = CreateFrozen("#FEF3C7");
    private static readonly SolidColorBrush ErrorBg = CreateFrozen("#FEE2E2");
    private static readonly SolidColorBrush MutedBg = CreateFrozen("#F1F5F9");

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is PlayTimeKeyType keyType
            ? keyType switch
            {
                PlayTimeKeyType.MinecraftPlayTime => ModernBg,
                PlayTimeKeyType.MinecraftPlayOneMinute => MidBg,
                PlayTimeKeyType.StatPlayOneMinute => LegacyBg,
                PlayTimeKeyType.ParseError => ErrorBg,
                _ => MutedBg
            }
            : MutedBg;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();

    private static SolidColorBrush CreateFrozen(string hex)
    {
        var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
        brush.Freeze();
        return brush;
    }
}

public sealed class KeyTypeToForegroundConverter : IValueConverter
{
    private static readonly SolidColorBrush ModernFg = CreateFrozen("#1D4ED8");
    private static readonly SolidColorBrush MidFg = CreateFrozen("#4338CA");
    private static readonly SolidColorBrush LegacyFg = CreateFrozen("#B45309");
    private static readonly SolidColorBrush ErrorFg = CreateFrozen("#B91C1C");
    private static readonly SolidColorBrush MutedFg = CreateFrozen("#64748B");

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is PlayTimeKeyType keyType
            ? keyType switch
            {
                PlayTimeKeyType.MinecraftPlayTime => ModernFg,
                PlayTimeKeyType.MinecraftPlayOneMinute => MidFg,
                PlayTimeKeyType.StatPlayOneMinute => LegacyFg,
                PlayTimeKeyType.ParseError => ErrorFg,
                _ => MutedFg
            }
            : MutedFg;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();

    private static SolidColorBrush CreateFrozen(string hex)
    {
        var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
        brush.Freeze();
        return brush;
    }
}
