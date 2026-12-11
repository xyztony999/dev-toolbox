namespace DevToolbox.Client.Core.Theme;

/// <summary>主题偏好（沿承 frontend/src/theme.ts ThemePref；真值在服务端 clientsettings）。</summary>
public enum ThemePref
{
    System,
    Light,
    Dark,
    Custom,
}

public static class ThemePrefExtensions
{
    /// <summary>服务端 client.themeMode 值 ↔ 枚举。</summary>
    public static string ToWire(this ThemePref pref) => pref switch
    {
        ThemePref.System => "system",
        ThemePref.Light => "light",
        ThemePref.Dark => "dark",
        ThemePref.Custom => "custom",
        _ => "system",
    };

    public static ThemePref FromWire(string value) => value?.Trim().ToLowerInvariant() switch
    {
        "light" => ThemePref.Light,
        "dark" => ThemePref.Dark,
        "custom" => ThemePref.Custom,
        _ => ThemePref.System,
    };
}

/// <summary>
/// 主题语义等价迁移（D4 §14；与 theme.ts / clientsettings.NormalizeAccent 同规则）：
/// 默认强调色沿承旧 App.vue antTheme 深色主色 #58b8a4（浅色主题为 #3d8f7c，由主题资源静态色承担）；
/// #abc→#aabbcc 小写归一化；非法输入不落盘（返回空串）；
/// 派生色 shade/mix 供深浅色底推导柔和强调底色。
/// </summary>
public static class AccentPalette
{
    public const string DefaultAccent = "#a34b2a";

    /// <summary>与 clientsettings.NormalizeAccent 一致：#rgb 或 #rrggbb。</summary>
    public static bool ValidAccent(string value)
        => System.Text.RegularExpressions.Regex.IsMatch(value.Trim(), "^#([0-9a-fA-F]{3}|[0-9a-fA-F]{6})$");

    /// <summary>归一化 #abc 形式并统一小写；非法输入返回空串。</summary>
    public static string NormalizeAccent(string value)
    {
        var trimmed = value.Trim();
        if (!ValidAccent(trimmed))
        {
            return string.Empty;
        }
        var hex = trimmed.ToLowerInvariant();
        if (hex.Length == 4)
        {
            return $"#{hex[1]}{hex[1]}{hex[2]}{hex[2]}{hex[3]}{hex[3]}";
        }
        return hex;
    }

    public static (byte R, byte G, byte B) ParseHex(string value)
    {
        var hex = NormalizeAccent(value);
        if (string.IsNullOrEmpty(hex))
        {
            hex = DefaultAccent;
        }
        return (
            Convert.ToByte(hex.Substring(1, 2), 16),
            Convert.ToByte(hex.Substring(3, 2), 16),
            Convert.ToByte(hex.Substring(5, 2), 16));
    }

    private static string ToHex(int r, int g, int b)
    {
        static int Clamp(int v) => Math.Clamp(v, 0, 255);
        return $"#{Clamp(r):x2}{Clamp(g):x2}{Clamp(b):x2}";
    }

    /// <summary>按比例把两种颜色混合（theme.ts mix）。</summary>
    public static string Mix(string a, string b, double ratio)
    {
        var left = ParseHex(a);
        var right = ParseHex(b);
        return ToHex(
            (int)Math.Round(left.R + (right.R - left.R) * ratio),
            (int)Math.Round(left.G + (right.G - left.G) * ratio),
            (int)Math.Round(left.B + (right.B - left.B) * ratio));
    }

    /// <summary>提亮（ratio&gt;0 用于深色底）或压暗（ratio&lt;0 用于浅色底）保证对比度（theme.ts shade）。</summary>
    public static string Shade(string hex, double ratio)
    {
        var rgb = ParseHex(hex);
        if (ratio >= 0)
        {
            return ToHex(
                (int)Math.Round(rgb.R + (255 - rgb.R) * ratio),
                (int)Math.Round(rgb.G + (255 - rgb.G) * ratio),
                (int)Math.Round(rgb.B + (255 - rgb.B) * ratio));
        }
        return ToHex(
            (int)Math.Round(rgb.R * (1 + ratio)),
            (int)Math.Round(rgb.G * (1 + ratio)),
            (int)Math.Round(rgb.B * (1 + ratio)));
    }

    /// <summary>跟随系统判定（theme.ts resolveDark；custom 沿系统深浅）。</summary>
    public static bool ResolveDark(ThemePref pref, bool systemDark)
        => pref == ThemePref.Dark || ((pref == ThemePref.System || pref == ThemePref.Custom) && systemDark);
}
