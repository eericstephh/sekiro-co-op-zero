using SekiroCoopHub.Core.Abstractions;
using SekiroCoopHub.Core.Models;
using SekiroCoopHub.Infrastructure.Games;

namespace SekiroCoopHub.Tests;

public sealed class Me3ResolutionTests
{
    private static Me3Locator CreateLocator(params Me3InstallLocation[] discovered) =>
        new(new FakeMe3CandidateProvider(discovered), new TestLogger());

    [Fact]
    public void MissingExecutableIsReportedAsNotFound()
    {
        using var temp = new TempDir();

        var resolution = CreateLocator().Resolve(null);

        Assert.Equal(Me3TrustState.NotFound, resolution.State);
        Assert.Null(resolution.Path);
        Assert.False(resolution.IsTrusted);
        Assert.Empty(resolution.Candidates);
    }

    [Fact]
    public void ConfiguredPathThatDoesNotExistDoesNotFallBackToDiscovery()
    {
        using var temp = new TempDir();
        var discovered = temp.File("me3.exe");
        TestFiles.WriteMinimalExecutable(discovered);
        var configured = temp.File("missing-me3.exe");

        var resolution = CreateLocator(new Me3InstallLocation(discovered, Me3DiscoverySource.LocalPrograms))
            .Resolve(configured);

        Assert.Equal(Me3TrustState.ConfiguredMissing, resolution.State);
        Assert.False(resolution.IsTrusted);
        Assert.Equal(Path.GetFullPath(configured), resolution.Path);
        Assert.Single(resolution.Candidates);
        Assert.False(resolution.Candidates[0].IsValidExecutable);
        Assert.Contains("does not exist", resolution.Detail);
    }

    [Fact]
    public void ConfiguredFileThatIsNotAnExecutableIsInvalid()
    {
        using var temp = new TempDir();
        var path = temp.File("me3.exe");
        File.WriteAllText(path, "this is not a PE file");

        var resolution = CreateLocator().Resolve(path);

        Assert.Equal(Me3TrustState.ConfiguredInvalid, resolution.State);
        Assert.False(resolution.IsTrusted);
        Assert.Contains("not a valid executable", resolution.Detail);
    }

    [Fact]
    public void UnexpectedPathExecutableIsDiscoveredButNotTrusted()
    {
        using var temp = new TempDir();
        var path = temp.File("me3.exe");
        TestFiles.WriteMinimalExecutable(path);
        var locator = CreateLocator(new Me3InstallLocation(path, Me3DiscoverySource.PathEnvironment));

        var resolution = locator.Resolve(null);

        Assert.Equal(Me3TrustState.DiscoveredUnverified, resolution.State);
        Assert.False(resolution.IsTrusted);
        Assert.True(resolution.RequiresConfirmation);
        Assert.Equal(path, resolution.Path);
        Assert.Equal(Me3DiscoverySource.PathEnvironment, resolution.Source);
        Assert.Contains("not explicitly configured", resolution.Detail);
    }

    [Fact]
    public void ExplicitlyConfiguredExecutableIsValidatedAndTrusted()
    {
        using var temp = new TempDir();
        var path = temp.File("me3.exe");
        TestFiles.WriteMinimalExecutable(path);

        var resolution = CreateLocator().Resolve(path);

        Assert.Equal(Me3TrustState.ConfiguredValid, resolution.State);
        Assert.True(resolution.IsTrusted);
        Assert.Equal(path, resolution.Path);
        Assert.Equal(Me3DiscoverySource.ConfiguredPath, resolution.Source);
    }

    [Fact]
    public void ConfirmingADiscoveredPathMakesItTrusted()
    {
        using var temp = new TempDir();
        var path = temp.File("me3.exe");
        TestFiles.WriteMinimalExecutable(path);
        var locator = CreateLocator(new Me3InstallLocation(path, Me3DiscoverySource.Registry));

        var discovered = locator.Resolve(null);
        var confirmed = locator.Resolve(discovered.Path);

        Assert.Equal(Me3TrustState.DiscoveredUnverified, discovered.State);
        Assert.Equal(Me3TrustState.ConfiguredValid, confirmed.State);
        Assert.True(confirmed.IsTrusted);
    }

    [Fact]
    public void MultipleCandidatePathsAreAllReportedAndNoneIsAutoTrusted()
    {
        using var temp = new TempDir();
        var first = temp.File("a-me3.exe");
        var second = temp.File("b-me3.exe");
        var third = temp.File("c-me3.exe");
        TestFiles.WriteMinimalExecutable(first);
        TestFiles.WriteMinimalExecutable(second);
        TestFiles.WriteMinimalExecutable(third);

        var resolution = CreateLocator(
                new Me3InstallLocation(first, Me3DiscoverySource.Registry),
                new Me3InstallLocation(second, Me3DiscoverySource.LocalPrograms),
                new Me3InstallLocation(third, Me3DiscoverySource.PathEnvironment))
            .Resolve(null);

        Assert.Equal(Me3TrustState.DiscoveredUnverified, resolution.State);
        Assert.False(resolution.IsTrusted);
        Assert.Equal(3, resolution.Candidates.Count(c => c.IsValidExecutable));
        Assert.Equal(first, resolution.Path);
        Assert.Contains("3 candidate paths", resolution.Detail);
    }

    [Fact]
    public void BundledExecutableIsDiscoveredButStillNeedsConfirmation()
    {
        using var temp = new TempDir();
        var path = temp.File("me3.exe");
        TestFiles.WriteMinimalExecutable(path);

        var resolution = CreateLocator(new Me3InstallLocation(path, Me3DiscoverySource.BundledFolder))
            .Resolve(null);

        Assert.Equal(Me3TrustState.DiscoveredUnverified, resolution.State);
        Assert.Equal(Me3DiscoverySource.BundledFolder, resolution.Source);
        Assert.True(resolution.RequiresConfirmation);
        Assert.Contains("bundled with the launcher", resolution.Detail);
    }

    [Fact]
    public void DiscoveryFailureDoesNotThrowAndKeepsMe3NotFound()
    {
        var locator = new Me3Locator(new ThrowingMe3CandidateProvider(), new TestLogger());

        var resolution = locator.Resolve(null);

        Assert.Equal(Me3TrustState.NotFound, resolution.State);
        Assert.False(resolution.IsTrusted);
    }
}

internal sealed class FakeMe3CandidateProvider : IMe3CandidateProvider
{
    private readonly IReadOnlyList<Me3InstallLocation> _locations;

    public FakeMe3CandidateProvider(params Me3InstallLocation[] locations)
    {
        _locations = locations;
    }

    public IReadOnlyList<Me3InstallLocation> Discover() => _locations;
}

internal sealed class ThrowingMe3CandidateProvider : IMe3CandidateProvider
{
    public IReadOnlyList<Me3InstallLocation> Discover() =>
        throw new InvalidOperationException("Discovery must be best effort.");
}
