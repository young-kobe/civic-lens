namespace CivicLens.Infrastructure.Publication.Persistence;

internal sealed class WithdrawalTombstoneRow
{
    public string Kind { get; set; } = string.Empty;
    public string RecordId { get; set; } = string.Empty;
    public int WithdrawnRevisionNumber { get; set; }
    public int FirstWithdrawnRelease { get; set; }
    public long WithdrawnAtUtcTicks { get; set; }
    public string Note { get; set; } = string.Empty;
}
