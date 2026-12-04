namespace SekiroCoopHub.Infrastructure.Games;

public enum ExecutableValidity
{
    Missing,
    Invalid,
    Valid
}

public sealed record ExecutableCheck(ExecutableValidity Validity, string Message)
{
    public bool IsValid => Validity == ExecutableValidity.Valid;
}

public static class GameExecutableValidator
{
    /// <summary>
    /// Sekiro keeps its world data next to the executable as Data*.bhd / Data*.bdt pairs.
    /// A stray sekiro.exe (an unpacked patch) only carries a small .bhd header, so the bulk
    /// .bdt archive is the reliable sign of a complete install that can actually boot.
    /// </summary>
    public static bool HasGameDataArchives(string? gameDirectory)
    {
        if (string.IsNullOrWhiteSpace(gameDirectory) || !Directory.Exists(gameDirectory))
        {
            return false;
        }

        try
        {
            return Directory.EnumerateFiles(gameDirectory, "Data*.bdt")
                .Any(path => Path.GetExtension(path).Equals(".bdt", StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public static ExecutableCheck Validate(string? executablePath)
    {
        if (string.IsNullOrWhiteSpace(executablePath))
        {
            return new ExecutableCheck(ExecutableValidity.Missing, "Game executable not found.");
        }

        try
        {
            if (!File.Exists(executablePath))
            {
                return new ExecutableCheck(ExecutableValidity.Missing, "Game executable not found.");
            }

            var length = new FileInfo(executablePath).Length;
            if (length < 64)
            {
                return new ExecutableCheck(
                    ExecutableValidity.Invalid,
                    "The file is too small to be a Windows executable.");
            }

            using var stream = File.OpenRead(executablePath);
            Span<byte> header = stackalloc byte[64];
            if (stream.Read(header) != header.Length)
            {
                return new ExecutableCheck(
                    ExecutableValidity.Invalid,
                    "The file header could not be read.");
            }

            if (header[0] != (byte)'M' || header[1] != (byte)'Z')
            {
                return new ExecutableCheck(
                    ExecutableValidity.Invalid,
                    "The file does not have a Windows executable header.");
            }

            var peOffset = BitConverter.ToInt32(header.Slice(0x3C, 4));
            if (peOffset <= 0 || peOffset > length - 4)
            {
                return new ExecutableCheck(
                    ExecutableValidity.Invalid,
                    "The PE header offset is outside the file.");
            }

            stream.Position = peOffset;
            Span<byte> signature = stackalloc byte[4];
            if (stream.Read(signature) != signature.Length ||
                signature[0] != (byte)'P' ||
                signature[1] != (byte)'E' ||
                signature[2] != 0 ||
                signature[3] != 0)
            {
                return new ExecutableCheck(
                    ExecutableValidity.Invalid,
                    "The file does not contain a valid PE signature.");
            }

            return new ExecutableCheck(ExecutableValidity.Valid, "Executable validated.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return new ExecutableCheck(
                ExecutableValidity.Invalid,
                $"The executable could not be read: {ex.Message}");
        }
    }
}
