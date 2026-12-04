using System.Diagnostics;
using SekiroCoopHub.Core.Abstractions;
using SekiroCoopHub.Core.Models;

namespace SekiroCoopHub.Infrastructure.Games;

public sealed class GameVersionDetector : IGameVersionDetector
{
    public GameVersionEvidence Inspect(string? executablePath)
    {
        if (string.IsNullOrWhiteSpace(executablePath) || !File.Exists(executablePath))
        {
            return GameVersionEvidence.None;
        }

        try
        {
            var info = FileVersionInfo.GetVersionInfo(executablePath);
            var fileVersion = string.IsNullOrWhiteSpace(info.FileVersion) ? null : info.FileVersion.Trim();
            var productVersion = string.IsNullOrWhiteSpace(info.ProductVersion) ? null : info.ProductVersion.Trim();
            var display = fileVersion ?? productVersion;
            if (display is null)
            {
                return GameVersionEvidence.None;
            }

            return new GameVersionEvidence(
                fileVersion,
                productVersion,
                display,
                true,
                "Windows executable metadata (FileVersionInfo)",
                "Read from the executable's Windows version resource. This is display metadata only: it is not an " +
                "independent verification of the installed game build and is never used to decide compatibility.");
        }
        catch (Exception)
        {
            return GameVersionEvidence.None;
        }
    }
}
