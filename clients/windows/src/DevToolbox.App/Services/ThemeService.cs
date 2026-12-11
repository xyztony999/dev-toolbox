using DevToolbox.Client.Core.Models;
using DevToolbox.Client.Core.Rpc;
using DevToolbox.Client.Core.Theme;
using Microsoft.UI.Xaml;
using Windows.UI.ViewManagement;

namespace DevToolbox.App.Services;

/// <summary>
/// 主题与外观服务（F2 / D4 §14）：偏好真值在服务端 clientsettings（settings.get 读取，
/// settings.setTheme 写回）；客户端呈现 RequestedTheme + ThemeDictionaries accent 覆盖；
/// 自定义强调色校验/归一化与 clientsettings.NormalizeAccent 同规则（AccentPalette）。
/// </summary>
public sealed class ThemeService
{
    private static readonly Lazy<ThemeService> LazyInstance = new(() => new ThemeService());
    public static ThemeService Instance => LazyInstance.Value;

    private UISettings? _uiSettings;

    public ThemePref CurrentPref { get; private set; } = ThemePref.System;

    public string CurrentAccent { get; private set; } = AccentPalette.DefaultAccent;

    /// <summary>应用服务端偏好（mode + accent 已归一化）。</summary>
    public void Apply(string themeWire, string? accent)
    {
        CurrentPref = ThemePrefExtensions.FromWire(themeWire);
        if (!string.IsNullOrWhiteSpace(accent) && AccentPalette.ValidAccent(accent))
        {
            CurrentAccent = AccentPalette.NormalizeAccent(accent);
        }
        else
        {
            CurrentAccent = AccentPalette.DefaultAccent;
        }
        ApplyToElements();
    }

    private void ApplyToElements()
    {
        bool dark = AccentPalette.ResolveDark(CurrentPref, IsSystemDark());
        var theme = dark ? ElementTheme.Dark : ElementTheme.Light;

        Application.Current.Resources["DtRequestedTheme"] = theme;

        var accentColor = Microsoft.UI.ColorHelper.FromArgb(
            255,
            AccentPalette.ParseHex(CurrentAccent).R,
            AccentPalette.ParseHex(CurrentAccent).G,
            AccentPalette.ParseHex(CurrentAccent).B);

        // ThemeDictionaries：Light/Default 两套同值覆盖 accent 资源（自定义强调色语义）
        ApplyAccentToDictionary("Light", accentColor, darkBase: false);
        ApplyAccentToDictionary("Default", accentColor, darkBase: true);

        foreach (var window in WindowHostRegistry.Windows)
        {
            if (window.Content is FrameworkElement root)
            {
                root.RequestedTheme = theme;
            }
        }
    }

    private void ApplyAccentToDictionary(string key, Windows.UI.Color accent, bool darkBase)
    {
        var dictionaries = Application.Current.Resources.ThemeDictionaries;
        if (!dictionaries.TryGetValue(key, out var existing) || existing is not ResourceDictionary dict)
        {
            dict = new ResourceDictionary();
            dictionaries[key] = dict;
        }
        // accent 及派生色（theme.ts --accent-strong/--accent-soft 的等价映射）
        var strong = AccentPalette.Shade(CurrentAccent, darkBase ? 0.18 : -0.28);
        var softBase = darkBase ? "#23201c" : "#f7f4ee";
        var soft = AccentPalette.Mix(CurrentAccent, softBase, 0.82);
        var strongColor = ToColor(strong);
        var softColor = ToColor(soft);

        dict["SystemAccentColor"] = accent;
        dict["SystemAccentColorLight1"] = strongColor;
        dict["SystemAccentColorLight2"] = softColor;
        dict["SystemAccentColorLight3"] = softColor;
        dict["SystemAccentColorDark1"] = strongColor;
        dict["SystemAccentColorDark2"] = strongColor;
        dict["SystemAccentColorDark3"] = strongColor;
        dict["DtAccentBrush"] = new Microsoft.UI.Xaml.Media.SolidColorBrush(accent);
        dict["DtAccentStrongBrush"] = new Microsoft.UI.Xaml.Media.SolidColorBrush(strongColor);
        dict["DtAccentSoftBrush"] = new Microsoft.UI.Xaml.Media.SolidColorBrush(softColor);
    }

    private static Windows.UI.Color ToColor(string hex)
    {
        var (r, g, b) = AccentPalette.ParseHex(hex);
        return Microsoft.UI.ColorHelper.FromArgb(255, r, g, b);
    }

    private static bool IsSystemDark()
    {
        try
        {
            var uiSettings = new UISettings();
            var color = uiSettings.GetColorValue(UIColorType.Background);
            return (color.R + color.G + color.B) < 384;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>跟随系统：UISettings 颜色变化 → 重新应用（无主题切换事件依赖服务端）。</summary>
    public void StartSystemThemeWatch()
    {
        if (_uiSettings is not null)
        {
            return;
        }
        _uiSettings = new UISettings();
        _uiSettings.ColorValuesChanged += (_, _) =>
        {
            App.Current?.MainWindow?.DispatcherQueue.TryEnqueue(() =>
            {
                if (CurrentPref is ThemePref.System or ThemePref.Custom)
                {
                    ApplyToElements();
                }
            });
        };
    }
}

/// <summary>窗口注册表（主题应用需遍历所有已开窗口根元素）。</summary>
public static class WindowHostRegistry
{
    private static readonly List<Window> WindowsList = new();

    public static IReadOnlyList<Window> Windows
    {
        get
        {
            lock (WindowsList)
            {
                return WindowsList.ToList();
            }
        }
    }

    public static void Register(Window window)
    {
        lock (WindowsList)
        {
            WindowsList.Add(window);
        }
    }

    public static void Unregister(Window window)
    {
        lock (WindowsList)
        {
            WindowsList.Remove(window);
        }
    }
}
