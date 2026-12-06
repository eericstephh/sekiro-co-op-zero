namespace SekiroCoopHub.Core.Models;

public enum CrackedModPatchState
{
    /// <summary>The DLL is not a known Sekiro Co-op build this launcher can patch.</summary>
    UnknownFile,

    /// <summary>The official, unmodified release; the exe-size gate is still active.</summary>
    Official,

    /// <summary>The known compatibility patch is applied; the size gate is bypassed.</summary>
    Patched,

    /// <summary>
    /// An earlier launcher build applied an inverted patch (EB 18) that sent the
    /// size gate straight into its error block, so the mod always reported a wrong
    /// version. Applying the corrected patch repairs it.
    /// </summary>
    BrokenPatch,

    /// <summary>
    /// A build whose Rust source already accepts a modified 1.06 executable. There
    /// is no size-gate branch to patch (and nothing to restore).
    /// </summary>
    SourceFixed
}

/// <summary>
/// State of the optional cracked-build compatibility patch. It only touches the
/// exact official DLL whose SHA-256 is known, and keeps a verified backup.
/// </summary>
public sealed record CrackedModPatchStatus(
    CrackedModPatchState State,
    string Detail,
    string? DllPath = null,
    string? BackupPath = null,
    string? Sha256 = null)
{
    public bool CanApply => State is CrackedModPatchState.Official or CrackedModPatchState.BrokenPatch;
    public bool CanRestore => State is CrackedModPatchState.Patched or CrackedModPatchState.BrokenPatch;
    public bool IsPatched => State == CrackedModPatchState.Patched;
}
