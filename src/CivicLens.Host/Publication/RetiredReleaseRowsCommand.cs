using System.Globalization;
using CivicLens.Application.Publication;
using CivicLens.Core.Review;

namespace CivicLens.Host.Publication;

public static class RetiredReleaseRowsCommand
{
    public static bool Matches(string[] args) => args is ["releases", "retired", "prune", ..];

    public static Task<int> ExecuteAsync(string[] args, PruneRetiredReleaseRows prune, ReviewActor owner, TextWriter output, TextWriter error,
        CancellationToken cancellationToken) =>
        OwnerCommand.RunAsync(async () =>
        {
            if (args is not ["releases", "retired", "prune", var limitText]
                || !int.TryParse(limitText, NumberStyles.None, CultureInfo.InvariantCulture, out var limit) || limit < 1)
            {
                error.WriteLine("Use releases retired prune <limit>.");
                return 2;
            }
            CommandOutput.Write(output, await prune.ExecuteAsync(owner, limit, cancellationToken));
            return 0;
        }, error);
}
