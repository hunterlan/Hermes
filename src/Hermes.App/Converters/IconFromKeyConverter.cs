using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace Hermes.App.Converters;

/// <summary>Looks up an icon geometry by its resource key (e.g. "IconEnvironment"); null when the key is null or unknown.</summary>
public sealed class IconFromKeyConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        null => null,
        string key => FindIcon(key),
        _ => BindingOperations.DoNothing,
    };

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException("An icon cannot be turned back into its key.");

    private static Geometry? FindIcon(string key)
    {
        if (Application.Current is not { } application)
        {
            return null;
        }

        return application.TryFindResource(key, application.ActualThemeVariant, out var resource) ? resource as Geometry : null;
    }
}
