using System.Globalization;
using Avalonia;
using Avalonia.Data.Converters;

namespace DcAvalonia.App.Converters;

/// <summary>
/// Class that turns an icon resource key such as "IconHub" into the geometry stored under that key.
/// </summary>
public class IconConverter : IValueConverter
{
    /// <summary>
    /// Method that looks up the geometry for a key.
    /// </summary>
    public Object? Convert(Object? value, Type targetType, Object? parameter, CultureInfo culture)
    {
        Application? application = Application.Current;
        String? key = value as String;
        if (application == null || key == null)
        {
            return null;
        }
        Object? resource = null;
        bool found = application.TryGetResource(key, application.ActualThemeVariant, out resource);
        return found ? resource : null;
    }

    /// <summary>
    /// Method that is not supported, the conversion only goes one way.
    /// </summary>
    public Object? ConvertBack(Object? value, Type targetType, Object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}
