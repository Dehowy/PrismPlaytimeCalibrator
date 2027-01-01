using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;

namespace PrismPlaytimeCalibrator.App.Themes;

public enum AppThemeMode
{
    Light,
    Dark,
    HighContrast
}

/// <summary>
/// Follows Windows system Light / Dark / High Contrast appearance automatically
/// without exposing an app-specific appearance override (HIG: Dark Mode › Best practices).
/// </summary>
public static class ThemeManager
{
    private const string ThemeDictionaryTag = "Themes/Colors.";
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaUseImmersiveDarkModeLegacy = 19;

    private static Application? _app;
    private static bool _initialized;

    public static AppThemeMode CurrentTheme { get; private set; } = AppThemeMode.Light;

    public static event EventHandler<AppThemeMode>? ThemeChanged;

    public static void Initialize(Application app)
    {
        if (_initialized)
        {
            return;
        }

        _app = app;
        _initialized = true;

        ApplySystemTheme();
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        app.Exit += (_, _) => Dispose();
    }

    public static void Dispose()
    {
        if (!_initialized)
        {
            return;
        }

        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        _initialized = false;
        _app = null;
    }

    public static AppThemeMode DetectSystemTheme()
    {
        if (SystemParameters.HighContrast)
        {
            return AppThemeMode.HighContrast;
        }

        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (key?.GetValue("AppsUseLightTheme") is int value)
            {
                return value == 0 ? AppThemeMode.Dark : AppThemeMode.Light;
            }
        }
        catch
        {
            // Fall back to Light theme if registry access is unavailable.
        }

        return AppThemeMode.Light;
    }

    public static void ApplySystemTheme()
    {
        if (_app is null)
        {
            return;
        }

        var nextTheme = DetectSystemTheme();
        var uriPath = nextTheme switch
        {
            AppThemeMode.Dark => "Themes/Colors.Dark.xaml",
            AppThemeMode.HighContrast => "Themes/Colors.HighContrast.xaml",
            _ => "Themes/Colors.Light.xaml"
        };

        var merged = _app.Resources.MergedDictionaries;
        var existingIndex = -1;
        for (int i = 0; i < merged.Count; i++)
        {
            var src = merged[i].Source?.OriginalString;
            if (!string.IsNullOrEmpty(src) &&
                src.Contains(ThemeDictionaryTag, StringComparison.OrdinalIgnoreCase))
            {
                existingIndex = i;
                break;
            }
        }

        var newDict = new ResourceDictionary
        {
            Source = new Uri(uriPath, UriKind.Relative)
        };

        if (existingIndex >= 0)
        {
            merged[existingIndex] = newDict;
        }
        else
        {
            merged.Insert(0, newDict);
        }

        CurrentTheme = nextTheme;

        foreach (Window window in _app.Windows)
        {
            ApplyWindowTitleBarTheme(window);
        }

        ThemeChanged?.Invoke(null, nextTheme);
    }

    public static void ApplyWindowTitleBarTheme(Window window)
    {
        try
        {
            var handle = new WindowInteropHelper(window).Handle;
            if (handle == IntPtr.Zero)
            {
                return;
            }

            int useDark = CurrentTheme == AppThemeMode.Dark ? 1 : 0;
            int hr = DwmSetWindowAttribute(handle, DwmwaUseImmersiveDarkMode, ref useDark, sizeof(int));
            if (hr != 0)
            {
                _ = DwmSetWindowAttribute(handle, DwmwaUseImmersiveDarkModeLegacy, ref useDark, sizeof(int));
            }
        }
        catch
        {
            // Ignore on older OS builds where DWM dark title bar attribute is unsupported.
        }
    }

    private static void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category is not (UserPreferenceCategory.General or UserPreferenceCategory.Accessibility or UserPreferenceCategory.Color))
        {
            return;
        }

        if (_app is null)
        {
            return;
        }

        _app.Dispatcher.BeginInvoke(ApplySystemTheme);
    }

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(
        IntPtr hwnd,
        int dwAttribute,
        ref int pvAttribute,
        int cbAttribute);
}
