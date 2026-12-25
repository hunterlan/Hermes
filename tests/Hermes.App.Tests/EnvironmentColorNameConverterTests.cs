using System.Globalization;
using Avalonia.Data;
using Hermes.App.Converters;
using Hermes.Core.Models;

namespace Hermes.App.Tests;

public class EnvironmentColorNameConverterTests
{
    private static readonly EnvironmentColorNameConverter Converter = new();

    [Fact]
    public void Each_colour_is_named_after_itself_and_none_is_no_color()
    {
        Assert.Equal("No color", NameOf(EnvironmentColor.None));
        Assert.Equal("Red", NameOf(EnvironmentColor.Red));
        Assert.Equal("Teal", NameOf(EnvironmentColor.Teal));
    }

    [Fact]
    public void Unexpected_input_is_left_to_the_binding()
    {
        Assert.Equal(BindingOperations.DoNothing, Converter.Convert("Red", typeof(string), null, CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Convert_back_is_not_supported()
    {
        Assert.Throws<NotSupportedException>(() => Converter.ConvertBack("Red", typeof(EnvironmentColor), null, CultureInfo.InvariantCulture));
    }

    private static object? NameOf(EnvironmentColor color) => Converter.Convert(color, typeof(string), null, CultureInfo.InvariantCulture);
}
