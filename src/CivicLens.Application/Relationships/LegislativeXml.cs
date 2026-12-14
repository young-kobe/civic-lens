using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace CivicLens.Application.Relationships;

/// <summary>Reads pinned legislative XML the way the Python baseline's <c>ElementTree</c> calls do. The DTD reference in a bill file is ignored, never fetched.</summary>
internal static class LegislativeXml
{
    public static XElement Parse(byte[] content)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null };
        using var stream = new MemoryStream(content);
        using var reader = XmlReader.Create(stream, settings);
        return XDocument.Load(reader, LoadOptions.PreserveWhitespace).Root ?? throw new InvalidDataException("The XML document has no root element.");
    }

    /// <summary>The text before the first child element, or an empty string. This is <c>Element.text</c> and the result of <c>findtext</c> on an element that has no text.</summary>
    public static string DirectText(XElement? element)
    {
        var text = new StringBuilder();
        foreach (var node in element?.Nodes() ?? [])
        {
            if (node is XElement) break;
            if (node is XText content) text.Append(content.Value);
        }
        return text.ToString();
    }

    /// <summary>All the text inside an element, one piece per text node, joined by single spaces. This is <c>" ".join(element.itertext())</c>.</summary>
    public static string JoinedText(XElement element) => string.Join(' ', element.DescendantNodes().OfType<XText>().Select(text => text.Value));
}
