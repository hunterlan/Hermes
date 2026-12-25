using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Hermes.Core.Formatting;

public static class XmlFormatter
{
    /// <summary>
    /// Formats the text as XML. Text with a DOCTYPE is refused and handed back
    /// unchanged, so no entity is ever resolved from a response or request body.
    /// </summary>
    public static bool TryFormat(string text, out string formatted)
    {
        try
        {
            using var reader = CreateUntrustedReader(text);
            var doc = XDocument.Load(reader, LoadOptions.None);
            var sb = new StringBuilder();
            var settings = new XmlWriterSettings
            {
                Indent = true,
                IndentChars = "  ",
                OmitXmlDeclaration = doc.Declaration is null,
            };
            using (var writer = XmlWriter.Create(sb, settings))
            {
                doc.Save(writer);
            }

            formatted = sb.ToString();
            return true;
        }
        catch (XmlException)
        {
            formatted = text;
            return false;
        }
    }

    private static XmlReader CreateUntrustedReader(string text) => XmlReader.Create(new StringReader(text), new XmlReaderSettings
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        IgnoreWhitespace = true,
    });
}
