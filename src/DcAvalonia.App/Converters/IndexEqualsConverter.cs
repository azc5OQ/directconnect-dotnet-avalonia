using System.Globalization;
using Avalonia.Data.Converters;

namespace DcAvalonia.App.Converters;

/// <summary>
/// Class that checks whether a bound number equals the number in the converter parameter, used to show one section at a time.
/// </summary>
public class IndexEqualsConverter : IValueConverter
{
    /// <summary>
    /// Method that compares the value with the parameter.
    /// </summary>
    public Object? Convert(Object? value, Type targetType, Object? parameter, CultureInfo culture)
    {
        Int32 expected = -1;
        Int32.TryParse(parameter?.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out expected);
        return value is Int32 index && index == expected;
    }

    /// <summary>
    /// Method that is not supported, the conversion only goes one way.
    /// </summary>
    public Object? ConvertBack(Object? value, Type targetType, Object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}
