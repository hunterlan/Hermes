using System.Globalization;
using Avalonia.Data;
using Hermes.App.Converters;

namespace Hermes.App.Tests;

public class BoolToIndexConverterTests
{
    private static readonly BoolToIndexConverter Converter = new();

    [Fact]
    public void Flags_map_to_the_off_and_on_indexes()
    {
        Assert.Equal(0, Converter.Convert(false, typeof(int), null, CultureInfo.InvariantCulture));
        Assert.Equal(1, Converter.Convert(true, typeof(int), null, CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Indexes_map_back_to_flags_both_ways()
    {
        Assert.Equal(false, Converter.ConvertBack(0, typeof(bool), null, CultureInfo.InvariantCulture));
        Assert.Equal(true, Converter.ConvertBack(1, typeof(bool), null, CultureInfo.InvariantCulture));
        // A ComboBox with nothing selected reports -1; that is not "on".
        Assert.Equal(false, Converter.ConvertBack(-1, typeof(bool), null, CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Unexpected_input_is_left_to_the_binding()
    {
        Assert.Equal(BindingOperations.DoNothing, Converter.Convert("yes", typeof(int), null, CultureInfo.InvariantCulture));
        Assert.Equal(BindingOperations.DoNothing, Converter.ConvertBack("1", typeof(bool), null, CultureInfo.InvariantCulture));
    }
}
