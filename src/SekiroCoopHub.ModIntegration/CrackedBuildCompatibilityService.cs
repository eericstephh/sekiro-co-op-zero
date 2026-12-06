using SekiroCoopHub.Core.Abstractions;
using SekiroCoopHub.Core.Models;
using SekiroCoopHub.Core.Utilities;

namespace SekiroCoopHub.ModIntegration;

/// <summary>
/// Optional compatibility patch for cracked 1.06 executables whose repack changed
/// sekiro.exe. Sekiro Co-op refuses to start when the exe size is not the exact
/// Steam 1.06 size (68,005,144 bytes), even when the game itself is 1.06.
///
/// The patch only flips the DLL's own size-gate branch and only for the exact
/// official build whose SHA-256 is known. A verified backup is kept beside the
/// DLL and the original can be restored from the UI. It does not patch the game,
/// bypass Steam, or change any game file.
/// </summary>
public sealed class CrackedBuildCompatibilityService : ICrackedBuildCompatibilityService
{
    public const long ExpectedDllSize = OfficialModRelease.DllSize;
    public const long PatchOffset = 0x23C9B2;
    public const string OfficialDllSha256 = OfficialModRelease.DllSha256;
    public const string PatchedDllSha256 = OfficialModRelease.CrackedCompatDllSha256;
    public const string SourceFixedDllSha256 = OfficialModRelease.CoopFixDllSha256;
    public const long SourceFixedDllSize = OfficialModRelease.CoopFixDllSize;
    public const string BackupSuffix = ".official-backup";

    /// <summary>
    /// Hash of the earlier, inverted patch (EB 18 at the same offset). That byte
    /// pair jumps straight into the wrong-size error block, so the mod reported
    /// "Wrong Sekiro version" even on a matching exe. It is recognised only so the
    /// launcher can repair it; it is never produced again.
    /// </summary>
    public const string LegacyInvertedDllSha256 = OfficialModRelease.LegacyInvertedDllSha256;

    private static readonly byte[] OriginalBytes = { 0x75, 0x18 }; // jne: wrong size rejects
    private static readonly byte[] PatchedBytes = { 0x90, 0x90 };  // nop: size check never rejects
    private static readonly SemaphoreSlim Gate = new(1, 1);

    private readonly IAppLogger _logger;

    public CrackedBuildCompatibilityService(IAppLogger logger)
    {
        _logger = logger;
    }

    public CrackedModPatchStatus Inspect(string? dllPath)
    {
        if (string.IsNullOrWhiteSpace(dllPath) || !File.Exists(dllPath))
        {
            return new CrackedModPatchStatus(
                CrackedModPatchState.UnknownFile,
                "sekiro_coop.dll was not found, so the cracked-build patch cannot be inspected.");
        }

        try
        {
            var info = new FileInfo(dllPath);
            if (info.Length == SourceFixedDllSize)
            {
                var coopHash = ArtifactHasher.Sha256File(dllPath);
                if (string.Equals(coopHash, SourceFixedDllSha256, StringComparison.OrdinalIgnoreCase))
                {
                    return new CrackedModPatchStatus(
                        CrackedModPatchState.SourceFixed,
                        "This Sekiro Co-op build already accepts a modified 1.06 sekiro.exe in its own " +
                        "source, so no launcher patch is needed and none will be applied.",
                        dllPath,
                        null,
                        coopHash);
                }

                return new CrackedModPatchStatus(
                    CrackedModPatchState.UnknownFile,
                    $"sekiro_coop.dll is {info.Length:N0} bytes and its SHA-256 is not a known Sekiro " +
                    "Co-op build. The patch refuses to touch an unknown DLL.",
                    dllPath,
                    null,
                    coopHash);
            }

            if (info.Length != ExpectedDllSize)
            {
                return new CrackedModPatchStatus(
                    CrackedModPatchState.UnknownFile,
                    $"sekiro_coop.dll is {info.Length:N0} bytes; the known Sekiro Co-op build is " +
                    $"{ExpectedDllSize:N0} bytes. The patch refuses to touch an unknown DLL.",
                    dllPath);
            }

            var hash = ArtifactHasher.Sha256File(dllPath);
            var backup = dllPath + BackupSuffix;
            if (string.Equals(hash, OfficialDllSha256, StringComparison.OrdinalIgnoreCase))
            {
                return new CrackedModPatchStatus(
                    CrackedModPatchState.Official,
                    "The official Sekiro Co-op build is installed. The exe-size guard is still active; " +
                    "apply the compatibility patch only if a repack changed sekiro.exe.",
                    dllPath,
                    File.Exists(backup) ? backup : null,
                    hash);
            }

            if (string.Equals(hash, PatchedDllSha256, StringComparison.OrdinalIgnoreCase))
            {
                return new CrackedModPatchStatus(
                    CrackedModPatchState.Patched,
                    "The compatibility patch is applied. Sekiro Co-op accepts the modified 1.06 exe; " +
                    "the game build itself must still be 1.06.",
                    dllPath,
                    File.Exists(backup) ? backup : null,
                    hash);
            }

            if (string.Equals(hash, LegacyInvertedDllSha256, StringComparison.OrdinalIgnoreCase))
            {
                return new CrackedModPatchStatus(
                    CrackedModPatchState.BrokenPatch,
                    "An older launcher applied an inverted compatibility patch that makes Sekiro Co-op report " +
                    "\"Wrong Sekiro version\" on every launch. Apply the patch again to repair it.",
                    dllPath,
                    File.Exists(backup) ? backup : null,
                    hash);
            }

            return new CrackedModPatchStatus(
                CrackedModPatchState.UnknownFile,
                $"sekiro_coop.dll SHA-256 {hash} is not a known Sekiro Co-op build. The patch refuses to modify it.",
                dllPath,
                File.Exists(backup) ? backup : null,
                hash);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.Warn("CrackedPatch", "Could not inspect sekiro_coop.dll.", ex);
            return new CrackedModPatchStatus(
                CrackedModPatchState.UnknownFile,
                $"sekiro_coop.dll could not be read: {ex.Message}",
                dllPath);
        }
    }

    public async Task<CrackedModPatchStatus> ApplyAsync(string dllPath, CancellationToken cancellationToken = default)
    {
        await Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var status = Inspect(dllPath);
            if (status.State == CrackedModPatchState.Patched)
            {
                return status;
            }

            if (status.State is not (CrackedModPatchState.Official or CrackedModPatchState.BrokenPatch))
            {
                return status;
            }

            var bytes = await File.ReadAllBytesAsync(dllPath, cancellationToken).ConfigureAwait(false);
            var backupPath = dllPath + BackupSuffix;

            if (status.State == CrackedModPatchState.BrokenPatch)
            {
                // Repair the inverted patch to the official bytes before applying the fixed one.
                byte[]? repaired = null;
                if (File.Exists(backupPath) &&
                    string.Equals(ArtifactHasher.Sha256File(backupPath), OfficialDllSha256, StringComparison.OrdinalIgnoreCase))
                {
                    repaired = await File.ReadAllBytesAsync(backupPath, cancellationToken).ConfigureAwait(false);
                }

                repaired ??= RestoreOriginalBytes(bytes);
                if (repaired is null || Sha256(repaired) != OfficialDllSha256)
                {
                    return new CrackedModPatchStatus(
                        CrackedModPatchState.UnknownFile,
                        "The earlier patch could not be repaired to the known official DLL. Replace sekiro_coop.dll " +
                        "with the copy from the launcher package and try again.",
                        dllPath);
                }

                bytes = repaired;
            }
            else if (bytes.Length != ExpectedDllSize ||
                     bytes[PatchOffset] != OriginalBytes[0] ||
                     bytes[PatchOffset + 1] != OriginalBytes[1])
            {
                return new CrackedModPatchStatus(
                    CrackedModPatchState.UnknownFile,
                    "The expected exe-size guard was not found at the known offset. The DLL was not modified.",
                    dllPath);
            }

            if (!File.Exists(backupPath) ||
                !string.Equals(ArtifactHasher.Sha256File(backupPath), OfficialDllSha256, StringComparison.OrdinalIgnoreCase))
            {
                await File.WriteAllBytesAsync(backupPath, bytes, cancellationToken).ConfigureAwait(false);
            }

            bytes[PatchOffset] = PatchedBytes[0];
            bytes[PatchOffset + 1] = PatchedBytes[1];
            await WriteAtomicAsync(dllPath, bytes, cancellationToken).ConfigureAwait(false);

            var applied = Inspect(dllPath);
            if (applied.State != CrackedModPatchState.Patched)
            {
                // Never leave a half-patched DLL behind.
                await WriteAtomicAsync(dllPath, await File.ReadAllBytesAsync(backupPath, cancellationToken)
                    .ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
                return new CrackedModPatchStatus(
                    CrackedModPatchState.UnknownFile,
                    "The patch could not be verified and was rolled back from the backup.",
                    dllPath,
                    backupPath);
            }

            _logger.Info("CrackedPatch", "Applied the verified exe-size compatibility patch to sekiro_coop.dll.");
            return applied;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.Error("CrackedPatch", "Could not apply the cracked-build patch.", ex);
            return new CrackedModPatchStatus(
                CrackedModPatchState.UnknownFile,
                $"The compatibility patch could not be written: {ex.Message}",
                dllPath);
        }
        finally
        {
            Gate.Release();
        }
    }

    public async Task<CrackedModPatchStatus> RestoreAsync(string dllPath, CancellationToken cancellationToken = default)
    {
        await Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var status = Inspect(dllPath);
            if (status.State == CrackedModPatchState.Official)
            {
                return status;
            }

            if (status.State is not (CrackedModPatchState.Patched or CrackedModPatchState.BrokenPatch))
            {
                return status;
            }

            var bytes = await File.ReadAllBytesAsync(dllPath, cancellationToken).ConfigureAwait(false);
            var backupPath = dllPath + BackupSuffix;
            if (File.Exists(backupPath) &&
                string.Equals(ArtifactHasher.Sha256File(backupPath), OfficialDllSha256, StringComparison.OrdinalIgnoreCase))
            {
                bytes = await File.ReadAllBytesAsync(backupPath, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                bytes[PatchOffset] = OriginalBytes[0];
                bytes[PatchOffset + 1] = OriginalBytes[1];
            }

            await WriteAtomicAsync(dllPath, bytes, cancellationToken).ConfigureAwait(false);
            var restored = Inspect(dllPath);
            if (restored.State == CrackedModPatchState.Official)
            {
                _logger.Info("CrackedPatch", "Restored the official sekiro_coop.dll from the compatibility patch.");
            }

            return restored;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.Error("CrackedPatch", "Could not restore the official sekiro_coop.dll.", ex);
            return new CrackedModPatchStatus(
                CrackedModPatchState.UnknownFile,
                $"The official DLL could not be restored: {ex.Message}",
                dllPath);
        }
        finally
        {
            Gate.Release();
        }
    }

    private static async Task WriteAtomicAsync(
        string path,
        byte[] bytes,
        CancellationToken cancellationToken)
    {
        var temp = path + ".tmp-" + Guid.NewGuid().ToString("N");
        await File.WriteAllBytesAsync(temp, bytes, cancellationToken).ConfigureAwait(false);
        File.Move(temp, path, overwrite: true);
    }

    private static byte[]? RestoreOriginalBytes(byte[] bytes)
    {
        if (bytes.Length != ExpectedDllSize ||
            bytes[PatchOffset] != 0xEB ||
            bytes[PatchOffset + 1] != 0x18)
        {
            return null;
        }

        var copy = (byte[])bytes.Clone();
        copy[PatchOffset] = OriginalBytes[0];
        copy[PatchOffset + 1] = OriginalBytes[1];
        return copy;
    }

    private static string Sha256(byte[] bytes) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
}
