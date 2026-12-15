using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace UltimatePlayer.App.Infrastructure;

/// <summary>
/// Vrai → Visible ; faux → Collapsed. ConverterParameter="Invert" inverse ; "Hidden" masque sans libérer la place.
/// </summary>
public sealed class BoolToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var flag = value is true;
        var option = parameter as string;
        if (string.Equals(option, "Invert", StringComparison.OrdinalIgnoreCase))
        {
            flag = !flag;
        }

        if (flag)
        {
            return Visibility.Visible;
        }

        return string.Equals(option, "Hidden", StringComparison.OrdinalIgnoreCase) ? Visibility.Hidden : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Vrai si la valeur (enum, nombre…) est égale au paramètre ; sert aux boutons radio liés à un réglage.</summary>
public sealed class EqualsConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is not null && parameter is not null && string.Equals(value.ToString(), parameter.ToString(), StringComparison.OrdinalIgnoreCase);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not true || parameter is null)
        {
            return Binding.DoNothing;
        }

        var text = parameter.ToString()!;
        if (targetType.IsEnum)
        {
            return Enum.Parse(targetType, text, ignoreCase: true);
        }

        return System.Convert.ChangeType(text, targetType, CultureInfo.InvariantCulture);
    }
}

/// <summary>Inverse un booléen.</summary>
public sealed class NotConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not true;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not true;
}
