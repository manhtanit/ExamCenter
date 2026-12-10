using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace ExamCenter.Desktop.Controls;

/// <summary>true → Visible. ConverterParameter="invert" flips it. Non-bool values: non-null/non-empty → Visible.</summary>
public sealed class VisibleWhenConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var on = value switch
        {
            bool b => b,
            string s => s.Length > 0,
            int i => i != 0,
            null => false,
            _ => true,
        };
        if (parameter as string == "invert") on = !on;
        return on ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class InverseBoolConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not true;
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not true;
}

/// <summary>Two-way binding of a radio button to an enum/string/int value: IsChecked="{Binding Prop, Converter=..., ConverterParameter=Value}".</summary>
public sealed class EqualsConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        string.Equals(value?.ToString(), parameter?.ToString(), StringComparison.Ordinal);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not true) return Binding.DoNothing;
        if (targetType.IsEnum) return Enum.Parse(targetType, parameter!.ToString()!);
        if (targetType == typeof(int) || targetType == typeof(int?)) return int.Parse(parameter!.ToString()!, CultureInfo.InvariantCulture);
        if (targetType == typeof(bool) || targetType == typeof(bool?)) return bool.Parse(parameter!.ToString()!);
        return parameter!;
    }
}
