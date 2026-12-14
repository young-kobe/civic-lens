namespace CivicLens.Application.Relationships;

/// <summary>One bill of the metadata file. <paramref name="Key"/> is the Congress, the lower-case type and the number, such as <c>119s5</c>. Only the title is searched.</summary>
public sealed record BillRecord(string Key, DateOnly Date, string Title);
