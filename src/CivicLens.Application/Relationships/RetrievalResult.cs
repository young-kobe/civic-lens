using System.Collections.Immutable;

namespace CivicLens.Application.Relationships;

/// <summary><paramref name="Anchors"/> are the bills of stage 1, in the order that stage 2 used them. <paramref name="Bm25"/> is the plain lexical ranking. <paramref name="Bm25PlusVote"/> puts the two best sections first, then the votes on the bill of the best
/// section, then the rest of the ranking.</summary>
public sealed record RetrievalResult(RetrievalCase Case, ImmutableArray<BillAnchor> Anchors, ImmutableArray<string> Bm25, ImmutableArray<string> Bm25PlusVote)
{
    public const int TopSlots = 5;

    public bool GoldCompleteInTopSlots => !Case.Gold.IsEmpty && Case.Gold.All(Bm25PlusVote.Take(TopSlots).Contains);
}
