using System.Globalization;
using Avalonia.Data;
using Avalonia.Data.Converters;

namespace Hermes.App.Converters;

/// <summary>Maps a flag to the index of a two-item ComboBox (0 = off, 1 = on), and back.</summary>
public sealed class BoolToIndexConverter : IValueConverter
{
    private const int OffIndex = 0;
    private const int OnIndex = 1;

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        bool flag => flag ? OnIndex : OffIndex,
        _ => BindingOperations.DoNothing,
    };

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        int index => index == OnIndex,
        _ => BindingOperations.DoNothing,
    };
}
