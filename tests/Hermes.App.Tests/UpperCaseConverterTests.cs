using System.Globalization;
using Avalonia.Data;
using Hermes.App.Converters;

namespace Hermes.App.Tests;

public class UpperCaseConverterTests
{
    private static readonly UpperCaseConverter Converter = new();

    [Fact]
    public void Upper_cases_text_in_the_given_culture()
    {
        Assert.Equal("ENVIRONMENT", Converter.Convert("Environment", typeof(string), null, CultureInfo.InvariantCulture));
        // Turkish dotted i: the culture decides the result, not a fixed invariant rule.
        Assert.Equal("İ", Converter.Convert("i", typeof(string), null, new CultureInfo("tr-TR")));
    }

    [Fact]
    public void Null_becomes_an_empty_string()
    {
        Assert.Equal("", Converter.Convert(null, typeof(string), null, CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Unexpected_input_is_left_to_the_binding()
    {
        Assert.Equal(BindingOperations.DoNothing, Converter.Convert(42, typeof(string), null, CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Convert_back_is_not_supported()
    {
        Assert.Throws<NotSupportedException>(() => Converter.ConvertBack("X", typeof(string), null, CultureInfo.InvariantCulture));
    }
}
