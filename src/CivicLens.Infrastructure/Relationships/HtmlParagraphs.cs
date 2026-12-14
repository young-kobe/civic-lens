using System.Net;
using System.Text;
using CivicLens.Application.Relationships;

namespace CivicLens.Infrastructure.Relationships;

/// <summary>The paragraphs of an HTML page as the Python baseline's <c>HTMLParser</c> collects them. A paragraph starts at each start tag <c>p</c> and ends at the next
/// end tag <c>p</c>. Its text is the words between, with entities decoded. A new start tag before the end tag drops the unfinished paragraph.</summary>
public static class HtmlParagraphs
{
    private enum TokenKind { Text, Start, End }

    private readonly record struct Token(TokenKind Kind, string Value);

    public static List<string> Read(string html)
    {
        var paragraphs = new List<string>();
        StringBuilder? open = null;
        foreach (var token in Tokenize(html))
        {
            switch (token)
            {
                case { Kind: TokenKind.Start, Value: "p" }:
                    open = new StringBuilder();
                    break;
                case { Kind: TokenKind.Text }:
                    open?.Append(token.Value);
                    break;
                case { Kind: TokenKind.End, Value: "p" } when open is not null:
                    paragraphs.Add(TextWords.Collapse(open.ToString()));
                    open = null;
                    break;
            }
        }
        return paragraphs;
    }

    private static List<Token> Tokenize(string html)
    {
        var tokens = new List<Token>();
        var position = 0;
        while (position < html.Length)
        {
            var tagStart = html.IndexOf('<', position);
            if (tagStart < 0) tagStart = html.Length;
            if (tagStart > position) tokens.Add(new Token(TokenKind.Text, WebUtility.HtmlDecode(html[position..tagStart])));
            position = tagStart < html.Length ? ReadMarkup(html, tagStart, tokens) : html.Length;
        }
        return tokens;
    }

    /// <summary>Reads the markup that begins at <paramref name="start"/> and returns the position after it. A comment, declaration or instruction adds no token.</summary>
    private static int ReadMarkup(string html, int start, List<Token> tokens)
    {
        var next = start + 1 < html.Length ? html[start + 1] : '\0';
        if (html.AsSpan(start).StartsWith("<!--", StringComparison.Ordinal)) return SkipPast(html, "-->", start + 4);
        if (next is '!' or '?') return SkipPast(html, ">", start + 2);
        var isEnd = next == '/' && start + 2 < html.Length && char.IsAsciiLetter(html[start + 2]);
        if (!isEnd && !char.IsAsciiLetter(next))
        {
            tokens.Add(new Token(TokenKind.Text, "<"));
            return start + 1;
        }
        var nameStart = isEnd ? start + 2 : start + 1;
        var tagEnd = FindTagEnd(html, nameStart);
        if (tagEnd < 0) return html.Length;
        var name = TagName(html, nameStart);
        var selfClosing = !isEnd && html[tagEnd - 1] == '/';
        tokens.Add(new Token(isEnd ? TokenKind.End : TokenKind.Start, name));
        if (selfClosing) tokens.Add(new Token(TokenKind.End, name));
        if (!isEnd && !selfClosing && name is "script" or "style") return ReadRawText(html, name, tagEnd + 1, tokens);
        return tagEnd + 1;
    }

    private static string TagName(string html, int nameStart)
    {
        var end = nameStart;
        while (end < html.Length && html[end] is not ('\t' or '\n' or '\r' or '\f' or ' ' or '/' or '>' or '\0')) end++;
        return html[nameStart..end].ToLowerInvariant();
    }

    /// <summary>Finds the <c>&gt;</c> that ends a tag. A <c>&gt;</c> inside a quoted attribute value does not end it.</summary>
    private static int FindTagEnd(string html, int from)
    {
        var quote = '\0';
        var previous = '\0';
        for (var i = from; i < html.Length; i++)
        {
            var character = html[i];
            if (quote != '\0') quote = character == quote ? '\0' : quote;
            else if (character == '>') return i;
            else if (character is '"' or '\'' && previous == '=') quote = character;
            if (!char.IsWhiteSpace(character)) previous = character;
        }
        return -1;
    }

    private static int ReadRawText(string html, string name, int from, List<Token> tokens)
    {
        var close = html.IndexOf($"</{name}", from, StringComparison.OrdinalIgnoreCase);
        var end = close < 0 ? html.Length : close;
        tokens.Add(new Token(TokenKind.Text, html[from..end]));
        return end;
    }

    private static int SkipPast(string html, string marker, int from)
    {
        var found = html.IndexOf(marker, from, StringComparison.Ordinal);
        return found < 0 ? html.Length : found + marker.Length;
    }
}
