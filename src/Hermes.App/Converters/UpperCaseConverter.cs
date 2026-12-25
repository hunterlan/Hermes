using System.Globalization;
using Avalonia.Data;
using Avalonia.Data.Converters;

namespace Hermes.App.Converters;

/// <summary>Upper-cases caption text (the design's text-transform: uppercase), using the user's culture.</summary>
public sealed class UpperCaseConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        null => "",
        string text => culture.TextInfo.ToUpper(text),
        _ => BindingOperations.DoNothing,
    };

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException("Upper-casing cannot be undone.");
}
