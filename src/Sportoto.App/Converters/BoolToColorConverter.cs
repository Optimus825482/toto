using System.Globalization;

namespace Sportoto.App.Converters;

/// <summary>
/// bool → Color dönüştürücü.
/// true → aktif renk (#238636 yeşil), false → pasif renk (#21262d gri).
/// </summary>
public class BoolToColorConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is bool active && active)
            return Color.FromArgb("#238636"); // aktif: yeşil
        return Color.FromArgb("#21262d"); // pasif: koyu gri
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}
