using System.Globalization;
using Avalonia.Data;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Hermes.App.Converters;

namespace Hermes.App.Tests;

public class IconFromKeyConverterTests
{
    private static readonly IconFromKeyConverter Converter = new();

    [AvaloniaFact]
    public void A_known_key_gives_its_icon_geometry()
    {
        Assert.IsAssignableFrom<Geometry>(Converter.Convert("IconEnvironment", typeof(Geometry), null, CultureInfo.InvariantCulture));
    }

    [AvaloniaFact]
    public void An_unknown_or_missing_key_gives_no_icon()
    {
        Assert.Null(Converter.Convert("IconDoesNotExist", typeof(Geometry), null, CultureInfo.InvariantCulture));
        Assert.Null(Converter.Convert(null, typeof(Geometry), null, CultureInfo.InvariantCulture));
    }

    [AvaloniaFact]
    public void Unexpected_input_is_left_to_the_binding()
    {
        Assert.Equal(BindingOperations.DoNothing, Converter.Convert(42, typeof(Geometry), null, CultureInfo.InvariantCulture));
    }

    [AvaloniaFact]
    public void Convert_back_is_not_supported()
    {
        Assert.Throws<NotSupportedException>(() => Converter.ConvertBack(null, typeof(string), null, CultureInfo.InvariantCulture));
    }
}
