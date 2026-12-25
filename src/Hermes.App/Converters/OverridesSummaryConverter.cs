using System.Globalization;
using Avalonia.Data;
using Avalonia.Data.Converters;

namespace Hermes.App.Converters;

/// <summary>Summary of the request Settings section: says so when something overrides the app defaults, else nothing.</summary>
public sealed class OverridesSummaryConverter : IValueConverter
{
    private const string OverridesText = "Overrides app defaults";

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        bool hasOverrides => hasOverrides ? OverridesText : "",
        _ => BindingOperations.DoNothing,
    };

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException("A summary cannot be turned back into a flag.");
}
