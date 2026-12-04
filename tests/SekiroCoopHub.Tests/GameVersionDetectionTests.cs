using SekiroCoopHub.Core.Models;
using SekiroCoopHub.Infrastructure.Games;

namespace SekiroCoopHub.Tests;

public sealed class GameVersionDetectionTests
{
    [Fact]
    public void FileVersionInfoIsReportedAsExecutableMetadataOnly()
    {
        var evidence = new GameVersionDetector().Inspect(typeof(GameVersionDetector).Assembly.Location);

        Assert.True(evidence.IsKnown);
        Assert.Contains("metadata", evidence.Method, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("not an independent verification", evidence.Detail, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void DefaultBuildVerifierDoesNotGuessACompatibilityFromBuildId()
    {
        var evidence = CreateVerifier().Verify(typeof(GameVersionDetector).Assembly.Location, "1234567");

        Assert.Equal(GameBuildTrust.Unknown, evidence.Trust);
        Assert.Null(evidence.BuildLabel);
        Assert.Contains("1234567", evidence.Detail);
    }

    [Fact]
    public void MissingManifestEvidenceKeepsTheBuildUnknown()
    {
        var evidence = CreateVerifier().Verify(typeof(GameVersionDetector).Assembly.Location, null);

        Assert.Equal(GameBuildTrust.Unknown, evidence.Trust);
        Assert.Contains("could not be established", evidence.Detail);
    }

    [Fact]
    public void MissingExecutableIsNeverHashed()
    {
        var evidence = CreateVerifier().Verify("C:\\game\\does-not-exist.exe", "1234567");

        Assert.Equal(GameBuildTrust.Unknown, evidence.Trust);
        Assert.Null(evidence.BuildLabel);
    }

    private static GameBuildVerifier CreateVerifier() =>
        new(
            new FixedGameBuildCatalogProvider(
                GameBuildCatalogStatus.Untrusted("No trusted build catalog", "No catalog is configured.")),
            new TestLogger());
}
