namespace CivicLens.Application.Relationships;

/// <summary>The input of a retrieval run after every pinned file was verified. <paramref name="Documents"/> holds the bytes of the edition and vote files that the cases name, by file name.</summary>
public sealed record RetrievalBundle(string ManifestSha256, string CasesSha256, RetrievalCaseSet Cases, IReadOnlyDictionary<string, byte[]> Documents);
