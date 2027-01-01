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

/// <summary>
/// Maps a signed delta (in seconds) to a semantic state name ("Positive", "Negative", "Neutral")
/// so XAML DataTriggers can apply DynamicResource theme brushes and inclusive non-color icons.
/// </summary>
public sealed class DeltaSignConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is long delta)
        {
            if (delta > 0) return "Positive";
            if (delta < 0) return "Negative";
        }

        return "Neutral";
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class DeltaToBrushConverter : IValueConverter
{
    private static readonly SolidColorBrush FallbackPositive = CreateFrozen("#117A37");
    private static readonly SolidColorBrush FallbackNegative = CreateFrozen("#C81E25");
    private static readonly SolidColorBrush FallbackNeutral = CreateFrozen("#63636A");

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is long delta)
        {
            if (delta > 0) return ResolveBrush("PositiveTextBrush", FallbackPositive);
            if (delta < 0) return ResolveBrush("DangerTextBrush", FallbackNegative);
        }

        return ResolveBrush("LabelTertiaryBrush", FallbackNeutral);
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();

    internal static Brush ResolveBrush(string resourceKey, Brush fallback) =>
        Application.Current?.TryFindResource(resourceKey) as Brush ?? fallback;

    private static SolidColorBrush CreateFrozen(string hex)
    {
        var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
        brush.Freeze();
        return brush;
    }
}

public sealed class KeyTypeToBackgroundConverter : IValueConverter
{
    private static readonly SolidColorBrush FallbackModern = CreateFrozen("#E8F2FF");
    private static readonly SolidColorBrush FallbackMid = CreateFrozen("#EEF0FF");
    private static readonly SolidColorBrush FallbackLegacy = CreateFrozen("#FFF3DC");
    private static readonly SolidColorBrush FallbackError = CreateFrozen("#FDECEC");
    private static readonly SolidColorBrush FallbackMuted = CreateFrozen("#ECECF1");

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is PlayTimeKeyType keyType
            ? keyType switch
            {
                PlayTimeKeyType.MinecraftPlayTime => DeltaToBrushConverter.ResolveBrush("KeyModernBgBrush", FallbackModern),
                PlayTimeKeyType.MinecraftPlayOneMinute => DeltaToBrushConverter.ResolveBrush("KeyMidBgBrush", FallbackMid),
                PlayTimeKeyType.StatPlayOneMinute => DeltaToBrushConverter.ResolveBrush("KeyLegacyBgBrush", FallbackLegacy),
                PlayTimeKeyType.ParseError => DeltaToBrushConverter.ResolveBrush("KeyErrorBgBrush", FallbackError),
                _ => DeltaToBrushConverter.ResolveBrush("KeyMutedBgBrush", FallbackMuted)
            }
            : DeltaToBrushConverter.ResolveBrush("KeyMutedBgBrush", FallbackMuted);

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
    private static readonly SolidColorBrush FallbackModern = CreateFrozen("#0055B8");
    private static readonly SolidColorBrush FallbackMid = CreateFrozen("#3E35C4");
    private static readonly SolidColorBrush FallbackLegacy = CreateFrozen("#944A00");
    private static readonly SolidColorBrush FallbackError = CreateFrozen("#BD1B22");
    private static readonly SolidColorBrush FallbackMuted = CreateFrozen("#515158");

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is PlayTimeKeyType keyType
            ? keyType switch
            {
                PlayTimeKeyType.MinecraftPlayTime => DeltaToBrushConverter.ResolveBrush("KeyModernFgBrush", FallbackModern),
                PlayTimeKeyType.MinecraftPlayOneMinute => DeltaToBrushConverter.ResolveBrush("KeyMidFgBrush", FallbackMid),
                PlayTimeKeyType.StatPlayOneMinute => DeltaToBrushConverter.ResolveBrush("KeyLegacyFgBrush", FallbackLegacy),
                PlayTimeKeyType.ParseError => DeltaToBrushConverter.ResolveBrush("KeyErrorFgBrush", FallbackError),
                _ => DeltaToBrushConverter.ResolveBrush("KeyMutedFgBrush", FallbackMuted)
            }
            : DeltaToBrushConverter.ResolveBrush("KeyMutedFgBrush", FallbackMuted);

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();

    private static SolidColorBrush CreateFrozen(string hex)
    {
        var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
        brush.Freeze();
        return brush;
    }
}
