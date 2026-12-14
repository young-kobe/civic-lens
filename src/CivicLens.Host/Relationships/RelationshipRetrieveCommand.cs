using CivicLens.Application.Relationships;

namespace CivicLens.Host.Relationships;

/// <summary>The owner command that replays the lexical retrieval baseline over a folder of pinned inputs. It calls no model and touches no database.
/// It writes a JSON report under the artifact directory.</summary>
public static class RelationshipRetrieveCommand
{
    public const string Usage = "Use relationships retrieve --bundle <dir>. The folder holds the pinned input files and copies of sources.json and cases.json " +
        "from docs/connected-records/experiments/evidence-trials.";
    public const string ReportDirectory = "relationship-retrieval";

    public static bool Matches(string[] args) => args is ["relationships", "retrieve", ..];

    public static Task<int> ExecuteAsync(string[] args, RetrieveRelationshipCandidates retrieve, string artifactDirectory, TextWriter output, TextWriter error,
        TimeProvider clock, CancellationToken cancellationToken) =>
        OwnerCommand.RunAsync(async () =>
        {
            if (args is not ["relationships", "retrieve", "--bundle", var directory]) throw new ArgumentException(Usage);
            try
            {
                var report = await retrieve.ExecuteAsync(directory, cancellationToken);
                var reportFile = await WriteReportAsync(report, artifactDirectory, clock.GetUtcNow(), cancellationToken);
                CommandOutput.Write(output, new { reportFile, report.RetrievalMethodVersion, report.ManifestSha256 });
                return 0;
            }
            catch (RetrievalBundleException refusal)
            {
                error.WriteLine(refusal.Message);
                return 1;
            }
        }, error);

    private static async Task<string> WriteReportAsync(RetrievalReport report, string artifactDirectory, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var directory = Path.Combine(artifactDirectory, ReportDirectory);
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, $"{now:yyyyMMddTHHmmssZ}.json");
        await using var file = new StreamWriter(path, append: false);
        CommandOutput.Write(file, report);
        await file.FlushAsync(cancellationToken);
        return path;
    }
}
