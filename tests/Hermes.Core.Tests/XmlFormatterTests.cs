using System.Diagnostics;
using System.Text;
using Hermes.Core.Formatting;

namespace Hermes.Core.Tests;

public class XmlFormatterTests
{
    private const string SecretFileText = "TOP-SECRET-FILE-CONTENT";
    private const int NestedEntityLevels = 9;
    private const int NestedEntityRepeats = 10;
    private const int SmallEntityLevels = 2;
    private const int SmallEntityRepeats = 3;
    private static readonly TimeSpan MaximumNestedEntityTime = TimeSpan.FromSeconds(5);

    [Theory]
    [InlineData("<p>Hello <b>big</b> world</p>", "<p>Hello <b>big</b> world</p>")]
    [InlineData("<root>\n  <a>1</a>\n  <b>\n    <c/>\n  </b>\n</root>", "<root>\n  <a>1</a>\n  <b>\n    <c />\n  </b>\n</root>")]
    [InlineData("<r><![CDATA[ x < y &  ]]></r>", "<r><![CDATA[ x < y &  ]]></r>")]
    [InlineData("<x:a xmlns:x=\"urn:x\" xmlns=\"urn:d\"><x:b/><c/></x:a>", "<x:a xmlns:x=\"urn:x\" xmlns=\"urn:d\">\n  <x:b />\n  <c />\n</x:a>")]
    public void Ordinary_xml_formats_exactly_as_before(string input, string expected)
    {
        Assert.True(XmlFormatter.TryFormat(input, out var formatted));
        Assert.Equal(expected, formatted.ReplaceLineEndings("\n"));
    }

    [Fact]
    public void External_entity_is_not_read_and_the_text_is_returned_raw()
    {
        var secretPath = Path.Combine(Path.GetTempPath(), $"hermes-xml-{Guid.NewGuid():N}.txt");
        File.WriteAllText(secretPath, SecretFileText);
        try
        {
            var text = $"<!DOCTYPE r [<!ENTITY x SYSTEM \"{new Uri(secretPath).AbsoluteUri}\">]><r>&x;</r>";

            Assert.False(XmlFormatter.TryFormat(text, out var formatted));

            Assert.Equal(text, formatted);
            Assert.DoesNotContain(SecretFileText, formatted);
        }
        finally
        {
            File.Delete(secretPath);
        }
    }

    [Fact]
    public void Small_nested_entities_are_not_expanded()
    {
        var text = BuildNestedEntityDocument(SmallEntityLevels, SmallEntityRepeats);

        Assert.False(XmlFormatter.TryFormat(text, out var formatted));
        Assert.Equal(text, formatted);
    }

    [Fact]
    public void Nested_entities_are_refused_quickly_and_returned_raw()
    {
        var text = BuildNestedEntityDocument(NestedEntityLevels, NestedEntityRepeats);
        var stopwatch = Stopwatch.StartNew();

        var ok = XmlFormatter.TryFormat(text, out var formatted);

        stopwatch.Stop();
        Assert.False(ok);
        Assert.Equal(text, formatted);
        Assert.True(stopwatch.Elapsed < MaximumNestedEntityTime, $"Took {stopwatch.Elapsed}");
    }

    [Fact]
    public void Doctype_without_external_reference_is_returned_raw()
    {
        var text = "<!DOCTYPE note [<!ELEMENT note (#PCDATA)>]><note>hi</note>";

        Assert.False(XmlFormatter.TryFormat(text, out var formatted));
        Assert.Equal(text, formatted);
    }

    private static string BuildNestedEntityDocument(int levels, int repeats)
    {
        var entities = new StringBuilder("<!ENTITY e0 \"lol\">");
        for (var level = 1; level <= levels; level++)
        {
            var previous = $"&e{level - 1};";
            entities.Append($"<!ENTITY e{level} \"{string.Concat(Enumerable.Repeat(previous, repeats))}\">");
        }
        return $"<?xml version=\"1.0\"?><!DOCTYPE lolz [{entities}]><lolz>&e{levels};</lolz>";
    }
}
