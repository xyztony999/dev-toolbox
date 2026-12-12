using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace DevToolbox.App.Views;

/// <summary>
/// Ui 静态格式化方法的 IValueConverter 承载（D4 §0 差异备案：WinUI x:Bind 函数绑定
/// 在 Avalonia 对应 {Binding X, Converter=…}；每个转换器委托 Ui 同名逻辑，零逻辑分叉）。
/// </summary>
public static class UiConverters
{
    public static readonly UiLocalTimeConverter LocalTime = new();
    public static readonly UiRequirementStatusConverter RequirementStatus = new();
    public static readonly UiPackageStateConverter PackageState = new();
    public static readonly UiPackageStateBrushConverter PackageStateBrush = new();
    public static readonly UiAvailabilityTextConverter AvailabilityText = new();
    public static readonly UiDigest12Converter Digest12 = new();
    public static readonly UiToolAvailableTextConverter ToolAvailableText = new();
    public static readonly UiToolAvailableBrushConverter ToolAvailableBrush = new();
    public static readonly UiStatusBrushConverter StatusBrush = new();
    public static readonly UiAccentBrushConverter AccentBrush = new();
}

public sealed class UiLocalTimeConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => Ui.LocalTime(value as string);
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class UiRequirementStatusConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => Ui.RequirementStatus(value as string ?? string.Empty);
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class UiPackageStateConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => Ui.PackageState(value as string ?? string.Empty);
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class UiPackageStateBrushConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => Ui.PackageStateBrush(value as string ?? string.Empty);
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class UiAvailabilityTextConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => Ui.AvailabilityText(value is bool b && b);
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class UiDigest12Converter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is string s ? Ui.Digest12(s) : string.Empty;
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class UiToolAvailableTextConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => Ui.ToolAvailableText(value is bool b && b);
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class UiToolAvailableBrushConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => Ui.ToolAvailableBrush(value is bool b && b);
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class UiStatusBrushConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => Ui.StatusBrush(value as string ?? string.Empty);
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class UiAccentBrushConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => Ui.AccentBrush(value as string);
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
