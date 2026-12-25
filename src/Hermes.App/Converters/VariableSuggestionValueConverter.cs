using System.Globalization;
using Avalonia.Data.Converters;

namespace Hermes.App.Converters;

/// <summary>The text beside a suggested variable's name: its value, "(empty)" for an empty one, "dynamic" when it has none.</summary>
public sealed class VariableSuggestionValueConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value switch
        {
            null => "dynamic",
            "" => "(empty)",
            _ => value,
        };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
