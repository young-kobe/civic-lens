namespace CivicLens.Publication.Contracts;

/// <summary>The part of one Congress.gov action that the rules of <see cref="BillHistoryRules"/> read.</summary>
public sealed record BillHistoryAction(string Text, string? Type);
