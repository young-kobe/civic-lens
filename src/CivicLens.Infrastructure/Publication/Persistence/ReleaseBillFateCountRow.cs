using CivicLens.Publication.Contracts;

namespace CivicLens.Infrastructure.Publication.Persistence;

/// <summary>The bills of one Congress that began in one chamber in one release, and how many of them passed a chamber. Bills with no stored stage are counted apart.</summary>
internal sealed class ReleaseBillFateCountRow
{
    public int ReleaseNumber { get; set; }
    public int Congress { get; set; }
    public PublishedChamber OriginChamber { get; set; }
    public int Bills { get; set; }
    public int PassedChamber { get; set; }
    public int UnknownStage { get; set; }
}
