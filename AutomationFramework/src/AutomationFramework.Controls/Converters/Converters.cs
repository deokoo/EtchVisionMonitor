using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using AutomationFramework.Controls.Localization;

namespace AutomationFramework.Controls.Converters;

/// <summary>枚举值 → 本地化文本：<c>ConverterParameter</c> 为词条前缀（如 "DeviceState."）。</summary>
public sealed class EnumTextConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is null)
        {
            return string.Empty;
        }

        var prefix = parameter?.ToString() ?? string.Empty;
        var key = prefix + value;
        var text = Loc.Instance[key];
        return string.Equals(text, key, StringComparison.Ordinal) ? value.ToString()! : text;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

/// <summary>
/// 枚举值 → 本地化文本的多值版本：<c>values[0]</c> 为枚举值，其余值仅作为语言变化的刷新触发源。
/// </summary>
public sealed class EnumTextMultiConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        if (values.Length == 0 || values[0] is null)
        {
            return string.Empty;
        }

        var prefix = parameter?.ToString() ?? string.Empty;
        var key = prefix + values[0];
        var text = Loc.Instance[key];
        return string.Equals(text, key, StringComparison.Ordinal) ? values[0].ToString()! : text;
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
        targetTypes.Select(_ => Binding.DoNothing).ToArray();
}

/// <summary>
/// 设备扩展信息键 → 本地化标签：<c>values[0]</c> 为键名，其余值仅作为语言变化的刷新触发源。
/// 按 "Detail." + 键名 取词；缺少词条时直接显示键名（如 PLC 地址 D100）；
/// 以 ".Readback" 结尾的键显示为“参数标签 + 回读”。
/// </summary>
public sealed class DetailKeyTextConverter : IMultiValueConverter
{
    private const string Prefix = "Detail.";
    private const string ReadbackSuffix = ".Readback";

    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        if (values.Length == 0 || values[0] is null)
        {
            return string.Empty;
        }

        var key = values[0].ToString()!;
        var text = Resolve(key);
        if (!string.Equals(text, key, StringComparison.Ordinal))
        {
            return text;
        }

        if (key.EndsWith(ReadbackSuffix, StringComparison.Ordinal))
        {
            var baseLabel = Resolve(key[..^ReadbackSuffix.Length]);
            return Loc.Instance.Format("Detail.ReadbackFormat", baseLabel);
        }

        return key;
    }

    private static string Resolve(string key)
    {
        var fullKey = Prefix + key;
        var text = Loc.Instance[fullKey];
        return string.Equals(text, fullKey, StringComparison.Ordinal) ? key : text;
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
        targetTypes.Select(_ => Binding.DoNothing).ToArray();
}

/// <summary>值等于 <c>ConverterParameter</c> 时返回 true（字符串忽略大小写比较）。</summary>
public sealed class IsEqualConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is null || parameter is null)
        {
            return false;
        }

        return value is string text
            ? string.Equals(text, parameter.ToString(), StringComparison.OrdinalIgnoreCase)
            : value.Equals(parameter);
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

/// <summary>布尔取反。</summary>
public sealed class InverseBooleanConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is bool boolean ? !boolean : true;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is bool boolean ? !boolean : false;
}

/// <summary>double 格式化为文本，<c>ConverterParameter</c> 为小数位数；非数值显示 "—"。</summary>
public sealed class DoubleTextConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is not double number || double.IsNaN(number))
        {
            return "—";
        }

        var decimals = int.TryParse(parameter?.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : 2;
        return number.ToString("F" + decimals, CultureInfo.CurrentCulture);
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

/// <summary>按 (Value - Minimum) / (Maximum - Minimum) 把轨道总宽换算为填充宽度。</summary>
public sealed class RatioWidthConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        if (values.Length < 4 ||
            values[0] is not double value ||
            values[1] is not double minimum ||
            values[2] is not double maximum ||
            values[3] is not double trackWidth)
        {
            return 0d;
        }

        var range = maximum - minimum;
        if (double.IsNaN(value) || range <= 0 || trackWidth <= 0)
        {
            return 0d;
        }

        var ratio = Math.Max(0d, Math.Min(1d, (value - minimum) / range));
        return ratio * trackWidth;
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
        targetTypes.Select(_ => Binding.DoNothing).ToArray();
}

/// <summary>数量为 0 时返回 Visible（用于空状态提示）。</summary>
public sealed class ZeroToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var isEmpty = value switch
        {
            null => true,
            int count => count == 0,
            System.Collections.ICollection collection => collection.Count == 0,
            _ => false
        };
        return isEmpty ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

/// <summary>null → Visible；<c>ConverterParameter</c> 为 "Invert" 时非 null → Visible（用于空状态提示与内容面板二选一显示）。</summary>
public sealed class NullToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var invert = string.Equals(parameter as string, "Invert", StringComparison.OrdinalIgnoreCase);
        return (value is null) ^ invert ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}
