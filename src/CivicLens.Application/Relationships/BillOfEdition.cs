using System.Text.RegularExpressions;

namespace CivicLens.Application.Relationships;

/// <summary>The bill key of an edition name such as <c>119s5es</c>, which is <c>119s5</c>.</summary>
internal static partial class BillOfEdition
{
    [GeneratedRegex(@"\A([0-9]+(?:hr|s)[0-9]+)[a-z]+\z")]
    private static partial Regex Pattern();

    public static string Read(string edition) =>
        Pattern().Match(edition) is { Success: true } match ? match.Groups[1].Value : throw new InvalidDataException($"The edition name {edition} is not a bill edition.");
}
