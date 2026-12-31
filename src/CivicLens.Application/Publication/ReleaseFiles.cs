using CivicLens.Publication.Contracts;

namespace CivicLens.Application.Publication;

/// <summary>Owns the test that a release folder holds its files on this machine. The manifest is the proof.</summary>
public static class ReleaseFiles
{
    public static async Task<bool> ExistAsync(IReleaseDirectory releases, string directoryName, CancellationToken cancellationToken)
    {
        try
        {
            _ = await releases.ReadFileAsync(directoryName, PublicationProtocol.ManifestPath, PublicationProtocol.MaximumManifestBytes, cancellationToken);
            return true;
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return false;
        }
    }
}
