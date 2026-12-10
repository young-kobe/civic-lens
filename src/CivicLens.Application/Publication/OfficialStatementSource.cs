namespace CivicLens.Application.Publication;

/// <summary>One enabled watched statement source and its configured root URL, used to isolate root-check attempts from child article fetches.</summary>
public sealed record OfficialStatementSource(string SourceId, string RootUrl);
