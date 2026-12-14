namespace CivicLens.Application.Relationships;

/// <summary>Splits text into words on whitespace as the Python baseline's <c>str.split()</c> does: any Unicode whitespace, and the four separators U+001C to U+001F.</summary>
public static class TextWords
{
    private static readonly char[] Separators = [.. Enumerable.Range(0, char.MaxValue + 1).Select(code => (char)code)
        .Where(character => char.IsWhiteSpace(character) || character is >= '\u001c' and <= '\u001f')];

    public static string[] Of(string text) => text.Split(Separators, StringSplitOptions.RemoveEmptyEntries);

    public static string Collapse(string text) => string.Join(' ', Of(text));
}
