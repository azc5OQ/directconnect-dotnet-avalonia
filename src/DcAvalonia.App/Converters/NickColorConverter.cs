using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;
using DcAvalonia.App.Services;

namespace DcAvalonia.App.Converters;

/// <summary>
/// Class that gives each nick a stable color, lighter on dark themes and darker on light themes.
/// </summary>
public class NickColorConverter : IValueConverter
{
    /// <summary>
    /// Method that turns a nick into a brush.
    /// </summary>
    public Object? Convert(Object? value, Type targetType, Object? parameter, CultureInfo culture)
    {
        String nick = value as String ?? String.Empty;
        Int32 hash = 17;
        foreach (Char character in nick)
        {
            hash = unchecked((hash * 31) + character);
        }
        Double hue = Math.Abs(hash % 360);
        Double lightness = ThemeService.IsDark ? 0.70 : 0.36;
        HslColor color = new(1, hue, 0.55, lightness);
        return new SolidColorBrush(color.ToRgb());
    }

    /// <summary>
    /// Method that is not supported, the conversion only goes one way.
    /// </summary>
    public Object? ConvertBack(Object? value, Type targetType, Object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}
