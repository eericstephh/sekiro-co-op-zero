using System.Security.Cryptography;
using System.Text.Json;
using SekiroCoopHub.Core.Abstractions;
using SekiroCoopHub.Core.Models;
using SekiroCoopHub.Infrastructure.Games;

namespace SekiroCoopHub.Tests;

public sealed class GameBuildCatalogTests
{
    [Fact]
    public void NoCatalogKeepsEveryBuildUnknown()
    {
        using var temp = new TempDir();
        var exe = temp.File("sekiro.exe");
        TestFiles.WriteMinimalExecutable(exe);
        var verifier = new GameBuildVerifier(
            new FixedGameBuildCatalogProvider(GameBuildCatalogStatus.Untrusted("No trusted build catalog", "None")),
            new TestLogger());

        var evidence = verifier.Verify(exe, null);

        Assert.Equal(GameBuildTrust.Unknown, evidence.Trust);
        Assert.Null(evidence.BuildLabel);
        Assert.DoesNotContain("supported", evidence.Detail, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void UnsignedCatalogCannotPromoteABuildToSupported()
    {
        using var temp = new TempDir();
        var exe = temp.File("sekiro.exe");
        TestFiles.WriteMinimalExecutable(exe);
        var verifier = new GameBuildVerifier(
            new FixedGameBuildCatalogProvider(
                GameBuildCatalogStatus.Untrusted("Unsigned", "Unsigned catalogs never verify a build.")),
            new TestLogger());

        var evidence = verifier.Verify(exe, null);

        Assert.Equal(GameBuildTrust.Unknown, evidence.Trust);
        Assert.Null(evidence.BuildLabel);
    }

    [Fact]
    public void TrustedCatalogWithoutMatchKeepsBuildUnknown()
    {
        using var temp = new TempDir();
        var exe = temp.File("sekiro.exe");
        TestFiles.WriteMinimalExecutable(exe);
        var catalog = TrustedCatalog(new GameBuildReference(
            "Steam build elsewhere",
            true,
            "Test evidence",
            "A different executable.",
            Sha256: new string('A', 64)));
        var verifier = new GameBuildVerifier(new FixedGameBuildCatalogProvider(catalog), new TestLogger());

        var evidence = verifier.Verify(exe, "999999");

        Assert.Equal(GameBuildTrust.Unknown, evidence.Trust);
        Assert.Contains("no match", evidence.Method, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("999999", evidence.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void TrustedCatalogHashMatchPromotesBuildToSupported()
    {
        using var temp = new TempDir();
        var exe = temp.File("sekiro.exe");
        TestFiles.WriteMinimalExecutable(exe);
        var catalog = TrustedCatalog(new GameBuildReference(
            "Steam 1.06 test",
            true,
            "Generated test fingerprint",
            "Test-only reference.",
            Sha256: TestFiles.Sha256OfFile(exe)));
        var verifier = new GameBuildVerifier(new FixedGameBuildCatalogProvider(catalog), new TestLogger());

        var evidence = verifier.Verify(exe, null);

        Assert.Equal(GameBuildTrust.VerifiedSupported, evidence.Trust);
        Assert.Equal("Steam 1.06 test", evidence.BuildLabel);
        Assert.Contains("SHA-256", evidence.Detail, StringComparison.Ordinal);
        Assert.Contains("Trusted build catalog", evidence.Method, StringComparison.Ordinal);
    }

    [Fact]
    public void TrustedCatalogHashMatchCanMarkBuildUnsupported()
    {
        using var temp = new TempDir();
        var exe = temp.File("sekiro.exe");
        TestFiles.WriteMinimalExecutable(exe);
        var catalog = TrustedCatalog(new GameBuildReference(
            "Steam build 1.5 test",
            false,
            "Generated test fingerprint",
            "Test-only reference.",
            Sha256: TestFiles.Sha256OfFile(exe)));
        var verifier = new GameBuildVerifier(new FixedGameBuildCatalogProvider(catalog), new TestLogger());

        var evidence = verifier.Verify(exe, null);

        Assert.Equal(GameBuildTrust.VerifiedUnsupported, evidence.Trust);
    }

    [Fact]
    public void TrustedCatalogSteamBuildIdMatchIsUsedWhenNoHashIsListed()
    {
        using var temp = new TempDir();
        var exe = temp.File("sekiro.exe");
        TestFiles.WriteMinimalExecutable(exe);
        var catalog = TrustedCatalog(new GameBuildReference(
            "Steam 1.06 by build id",
            true,
            "Generated test build id",
            "Test-only reference.",
            SteamBuildId: "1234567"));
        var verifier = new GameBuildVerifier(new FixedGameBuildCatalogProvider(catalog), new TestLogger());

        var evidence = verifier.Verify(exe, "1234567");

        Assert.Equal(GameBuildTrust.VerifiedSupported, evidence.Trust);
        Assert.Contains("Steam build id", evidence.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExecutableMetadataNeverDecidesCompatibilityWithoutACatalog()
    {
        using var temp = new TempDir();
        TestFiles.WriteMinimalExecutable(temp.File("sekiro.exe"));
        var metadata = new GameVersionEvidence(
            "1.5.0.0", "1.5.0.0", "1.5.0.0", true, "Test metadata", "Display only.");
        var service = new GameDetectionService(
            new TestLogger(),
            new FixedVersionDetector(metadata),
            new GameBuildVerifier(
                new FixedGameBuildCatalogProvider(GameBuildCatalogStatus.Untrusted("None", "No catalog.")),
                new TestLogger()));

        var result = await service.DetectInDirectoryAsync(temp.Path);

        Assert.Equal(GameCompatibility.Unknown, result.Compatibility);
        Assert.Equal("1.5.0.0", result.ExecutableMetadataDisplay);
        Assert.Equal("Unknown", result.GameBuildDisplay);
        Assert.DoesNotContain(result.Issues, issue => issue.Code is "build-supported" or "build-unsupported");
    }

    [Fact]
    public void MissingFilesYieldAnUntrustedStatus()
    {
        using var temp = new TempDir();
        var provider = CreateProvider(temp);

        var status = provider.Load();

        Assert.False(status.IsTrusted);
        Assert.Null(status.Catalog);
        Assert.Contains("No trusted build catalog", status.Method, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CatalogWithoutTrustRootIsRejected()
    {
        using var temp = new TempDir();
        var provider = CreateProvider(temp);
        await File.WriteAllTextAsync(provider.CatalogPath, CatalogJson(sha256: new string('B', 64)));

        var status = provider.Load();

        Assert.False(status.IsTrusted);
        Assert.Contains("trust root", status.Detail, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task UnsignedCatalogWithTrustRootIsRejected()
    {
        using var temp = new TempDir();
        var provider = CreateProvider(temp);
        await File.WriteAllTextAsync(provider.CatalogPath, CatalogJson(sha256: new string('B', 64)));
        using var rsa = RSA.Create(2048);
        await File.WriteAllTextAsync(provider.TrustRootPath, rsa.ExportSubjectPublicKeyInfoPem());

        var status = provider.Load();

        Assert.False(status.IsTrusted);
        Assert.Contains("signature", status.Detail, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SignedCatalogIsTrustedAndExposesItsEntries()
    {
        using var temp = new TempDir();
        var provider = CreateProvider(temp);
        var json = CatalogJson(sha256: new string('C', 64));
        using var rsa = RSA.Create(2048);
        await WriteSignedCatalogAsync(provider, json, rsa);

        var status = provider.Load();

        Assert.True(status.IsTrusted);
        Assert.NotNull(status.Catalog);
        Assert.Single(status.Catalog!.Entries);
        Assert.Equal("test-1", status.Catalog.CatalogVersion);
        Assert.Contains("Signed build catalog", status.Method, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TamperedCatalogFailsSignatureVerification()
    {
        using var temp = new TempDir();
        var provider = CreateProvider(temp);
        using var rsa = RSA.Create(2048);
        await WriteSignedCatalogAsync(provider, CatalogJson(sha256: new string('D', 64)), rsa);
        var tampered = CatalogJson(sha256: new string('E', 64));
        await File.WriteAllTextAsync(provider.CatalogPath, tampered);

        var status = provider.Load();

        Assert.False(status.IsTrusted);
        Assert.Contains("signature", status.Detail, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task UnsupportedSchemaVersionIsRejected()
    {
        using var temp = new TempDir();
        var provider = CreateProvider(temp);
        using var rsa = RSA.Create(2048);
        var json = CatalogJson(sha256: new string('F', 64), schemaVersion: 99);
        await WriteSignedCatalogAsync(provider, json, rsa);

        var status = provider.Load();

        Assert.False(status.IsTrusted);
        Assert.Contains("schema", status.Detail, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task EntryWithoutFingerprintOrEvidenceIsRejected()
    {
        using var temp = new TempDir();
        var provider = CreateProvider(temp);
        using var rsa = RSA.Create(2048);
        var json = CatalogJson(sha256: null);
        await WriteSignedCatalogAsync(provider, json, rsa);

        var status = provider.Load();

        Assert.False(status.IsTrusted);
        Assert.Contains("no SHA-256 or Steam build id", status.Detail, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task MalformedSha256IsRejected()
    {
        using var temp = new TempDir();
        var provider = CreateProvider(temp);
        using var rsa = RSA.Create(2048);
        var json = CatalogJson(sha256: "not-a-hash");
        await WriteSignedCatalogAsync(provider, json, rsa);

        var status = provider.Load();

        Assert.False(status.IsTrusted);
        Assert.Contains("64 hexadecimal", status.Detail, StringComparison.OrdinalIgnoreCase);
    }

    private static FileGameBuildCatalogProvider CreateProvider(TempDir temp)
    {
        var paths = new AppPaths(Path.Combine(temp.Path, "roaming"), Path.Combine(temp.Path, "local"));
        Directory.CreateDirectory(Path.Combine(paths.RoamingRoot, "build-catalog"));
        return new FileGameBuildCatalogProvider(paths, new TestLogger());
    }

    private static async Task WriteSignedCatalogAsync(
        FileGameBuildCatalogProvider provider,
        string json,
        RSA rsa)
    {
        var raw = System.Text.Encoding.UTF8.GetBytes(json);
        await File.WriteAllBytesAsync(provider.CatalogPath, raw);
        await File.WriteAllTextAsync(provider.TrustRootPath, rsa.ExportSubjectPublicKeyInfoPem());
        var signature = rsa.SignData(raw, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        await File.WriteAllTextAsync(provider.SignaturePath, Convert.ToBase64String(signature));
    }

    private static string CatalogJson(string? sha256, int schemaVersion = 1) =>
        JsonSerializer.Serialize(new
        {
            schemaVersion,
            catalogVersion = "test-1",
            trustRoot = "automated-test-root",
            entries = new[]
            {
                new
                {
                    buildLabel = "Steam 1.06 test",
                    supported = true,
                    evidenceSource = "Generated test fingerprint",
                    detail = "Test-only reference.",
                    sha256 = sha256,
                    steamBuildId = (string?)null
                }
            }
        });

    private static GameBuildCatalogStatus TrustedCatalog(params GameBuildReference[] entries) =>
        GameBuildCatalogStatus.Trusted(
            new GameBuildCatalog
            {
                CatalogVersion = "test-1",
                TrustRoot = "automated-test-root",
                Entries = entries
            },
            "Signed test catalog test-1",
            "Test-only trust root.");
}
