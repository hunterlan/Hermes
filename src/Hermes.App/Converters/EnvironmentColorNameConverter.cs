using System.Globalization;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Hermes.Core.Models;

namespace Hermes.App.Converters;

/// <summary>Spoken and tooltip name of an environment colour swatch ("No color", "Red", ...).</summary>
public sealed class EnvironmentColorNameConverter : IValueConverter
{
    private const string NoColorName = "No color";

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        EnvironmentColor.None => NoColorName,
        EnvironmentColor color => color.ToString(),
        _ => BindingOperations.DoNothing,
    };

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException("A colour name cannot be turned back into a colour.");
}
