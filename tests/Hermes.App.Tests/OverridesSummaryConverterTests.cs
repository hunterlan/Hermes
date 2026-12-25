using System.Globalization;
using Avalonia.Data;
using Hermes.App.Converters;

namespace Hermes.App.Tests;

public class OverridesSummaryConverterTests
{
    private static readonly OverridesSummaryConverter Converter = new();

    [Fact]
    public void Says_so_only_when_something_overrides_the_defaults()
    {
        Assert.Equal("Overrides app defaults", Converter.Convert(true, typeof(string), null, CultureInfo.InvariantCulture));
        Assert.Equal("", Converter.Convert(false, typeof(string), null, CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Unexpected_input_is_left_to_the_binding()
    {
        Assert.Equal(BindingOperations.DoNothing, Converter.Convert("true", typeof(string), null, CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Convert_back_is_not_supported()
    {
        Assert.Throws<NotSupportedException>(() => Converter.ConvertBack("", typeof(bool), null, CultureInfo.InvariantCulture));
    }
}
