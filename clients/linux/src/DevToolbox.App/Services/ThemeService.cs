using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using DevToolbox.Client.Core.Models;
using DevToolbox.Client.Core.Rpc;
using DevToolbox.Client.Core.Theme;

namespace DevToolbox.App.Services;

/// <summary>
/// 主题与外观服务（F2 / D4 §14）：偏好真值在服务端 clientsettings（settings.get 读取，
/// settings.setTheme 写回）；客户端呈现 ThemeVariant + ThemeDictionaries accent 覆盖；
/// 自定义强调色校验/归一化与 clientsettings.NormalizeAccent 同规则（AccentPalette）。
/// 与 Windows 侧同构，差异：ThemeVariant 取代 ElementTheme、Avalonia Dispatcher
/// 取代 DispatcherQueue（D4 §0 A-6 备案）。
/// </summary>
public sealed class ThemeService
{
    private static readonly Lazy<ThemeService> LazyInstance = new(() => new ThemeService());
    public static ThemeService Instance => LazyInstance.Value;

    private readonly List<Window> _windows = new();

    public ThemePref CurrentPref { get; private set; } = ThemePref.System;

    public string CurrentAccent { get; private set; } = AccentPalette.DefaultAccent;

    /// <summary>登记窗口（主题变更时统一刷新 RequestedThemeVariant）。</summary>
    public void Register(Window window)
    {
        if (!_windows.Contains(window))
        {
            _windows.Add(window);
        }
    }

    /// <summary>应用服务端偏好（mode + accent 已归一化）。</summary>
    public void Apply(string themeWire, string? accent)
    {
        CurrentPref = ThemePrefExtensions.FromWire(themeWire);
        CurrentAccent = !string.IsNullOrWhiteSpace(accent) && AccentPalette.ValidAccent(accent)
            ? AccentPalette.NormalizeAccent(accent)
            : AccentPalette.DefaultAccent;
        ApplyToElements();
    }

    private void ApplyToElements()
    {
        bool dark = AccentPalette.ResolveDark(CurrentPref, IsSystemDark());
        var variant = dark ? ThemeVariant.Dark : ThemeVariant.Light;

        Dispatcher.UIThread.Post(() =>
        {
            if (Application.Current is App app)
            {
                app.RequestedThemeVariant = variant;
            }
            foreach (var window in _windows)
            {
                window.RequestedThemeVariant = variant;
            }

            var accentColor = Color.Parse(NormalizeHex(CurrentAccent));
            // ThemeDictionaries：Light/Dark 两套同值覆盖 accent 资源（自定义强调色语义）
            ApplyAccentToDictionary(ThemeVariant.Light, accentColor, darkBase: false);
            ApplyAccentToDictionary(ThemeVariant.Dark, accentColor, darkBase: true);
        });
    }

    private static string NormalizeHex(string accent)
        => accent.StartsWith('#') ? accent : "#" + accent;

    private void ApplyAccentToDictionary(ThemeVariant key, Color accent, bool darkBase)
    {
        var app = Application.Current;
        if (app is null)
        {
            return;
        }
        if (!app.Resources.ThemeDictionaries.TryGetValue(key, out var existing) || existing is not ResourceDictionary dict)
        {
            dict = new ResourceDictionary();
            app.Resources.ThemeDictionaries[key] = dict;
        }
        var strong = AccentPalette.Shade(CurrentAccent, darkBase ? 0.18 : -0.28);
        var softBase = darkBase ? "#23201c" : "#f7f4ee";
        var soft = AccentPalette.Mix(CurrentAccent, softBase, 0.82);
        var strongColor = Color.Parse(NormalizeHex(strong));
        var softColor = Color.Parse(NormalizeHex(soft));

        dict["SystemAccentColor"] = accent;
        dict["DtAccentBrush"] = new SolidColorBrush(accent);
        dict["DtAccentStrongBrush"] = new SolidColorBrush(strongColor);
        dict["DtAccentSoftBrush"] = new SolidColorBrush(softColor);
    }

    private static bool IsSystemDark()
        => Application.Current?.ActualThemeVariant == ThemeVariant.Dark;
}
