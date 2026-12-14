namespace CivicLens.Application.Relationships;

/// <summary>One indexed text: a bill section window or a roll-call vote document. Windows of one section share its <paramref name="Id"/>.</summary>
public sealed record RetrievalPassage(string Id, string Text);
