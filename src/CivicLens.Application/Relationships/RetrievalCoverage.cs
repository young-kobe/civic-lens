namespace CivicLens.Application.Relationships;

/// <summary>The candidate coverage of the pilot with its denominator. A case with gold ids is answerable, and a case with none is insufficient. An answerable case is
/// covered when all its gold ids are in the first <see cref="RetrievalResult.TopSlots"/> joined candidates. Every case stays in a count, so a case with no anchor counts
/// as not covered.</summary>
public sealed record RetrievalCoverage(int Answerable, int Covered, int Insufficient)
{
    public static RetrievalCoverage Of(IReadOnlyCollection<RetrievalCaseReport> cases)
    {
        var answerable = cases.Count(retrieved => !retrieved.Gold.IsEmpty);
        return new RetrievalCoverage(answerable, cases.Count(retrieved => retrieved.GoldCompleteInTopFive), cases.Count - answerable);
    }
}
