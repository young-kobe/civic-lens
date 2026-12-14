using System.Collections.Immutable;

namespace CivicLens.Application.Relationships;

/// <summary>One quoted statement to retrieve for. <paramref name="Gold"/> holds the passage and vote ids a person judged sufficient, and is empty when the evidence is insufficient.</summary>
public sealed record RetrievalCase(string Name, DateOnly Cutoff, string SourceFile, string Label, string Quote, ImmutableArray<string> Gold);
