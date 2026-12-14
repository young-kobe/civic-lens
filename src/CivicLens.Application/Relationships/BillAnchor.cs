namespace CivicLens.Application.Relationships;

/// <summary>A bill that stage 1 picked, with the reason it was picked.</summary>
public sealed record BillAnchor(string Key, BillAnchorSource Source);

/// <summary><see cref="NamedBill"/>: the quote names the bill by its number. <see cref="TitleMatch"/>: the quote matches the bill title by BM25. A bill that both sources pick is a <see cref="NamedBill"/>.</summary>
public enum BillAnchorSource
{
    NamedBill,
    TitleMatch
}
