namespace SekiroCoopHub.ModIntegration;

public enum ModDllValidity
{
    Missing,
    Invalid,
    Valid
}

public sealed record ModDllCheck(ModDllValidity Validity, string Message)
{
    public bool IsValid => Validity == ModDllValidity.Valid;
}

public static class ModDllValidator
{
    private const ushort ImageFileDll = 0x2000;

    public static ModDllCheck Validate(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return new ModDllCheck(ModDllValidity.Missing, "sekiro_coop.dll was not found.");
        }

        try
        {
            var length = new FileInfo(path).Length;
            if (length < 64)
            {
                return new ModDllCheck(
                    ModDllValidity.Invalid,
                    "sekiro_coop.dll is too small to be a Windows DLL.");
            }

            using var stream = File.OpenRead(path);
            Span<byte> header = stackalloc byte[64];
            if (stream.Read(header) != header.Length ||
                header[0] != (byte)'M' ||
                header[1] != (byte)'Z')
            {
                return new ModDllCheck(
                    ModDllValidity.Invalid,
                    "sekiro_coop.dll does not have a Windows executable header.");
            }

            var peOffset = BitConverter.ToInt32(header.Slice(0x3C, 4));
            if (peOffset <= 0 || peOffset > length - 24)
            {
                return new ModDllCheck(
                    ModDllValidity.Invalid,
                    "The PE header offset of sekiro_coop.dll is outside the file.");
            }

            stream.Position = peOffset;
            Span<byte> signature = stackalloc byte[4];
            if (stream.Read(signature) != signature.Length ||
                signature[0] != (byte)'P' ||
                signature[1] != (byte)'E' ||
                signature[2] != 0 ||
                signature[3] != 0)
            {
                return new ModDllCheck(
                    ModDllValidity.Invalid,
                    "sekiro_coop.dll does not contain a valid PE signature.");
            }

            stream.Position = peOffset + 4 + 18;
            Span<byte> characteristics = stackalloc byte[2];
            if (stream.Read(characteristics) != characteristics.Length)
            {
                return new ModDllCheck(
                    ModDllValidity.Invalid,
                    "The PE optional header of sekiro_coop.dll is truncated.");
            }

            if ((BitConverter.ToUInt16(characteristics) & ImageFileDll) == 0)
            {
                return new ModDllCheck(
                    ModDllValidity.Invalid,
                    "sekiro_coop.dll is a PE file but it is not marked as a DLL.");
            }

            return new ModDllCheck(
                ModDllValidity.Valid,
                "sekiro_coop.dll is a structurally valid Windows DLL.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return new ModDllCheck(
                ModDllValidity.Invalid,
                $"sekiro_coop.dll could not be read: {ex.Message}");
        }
    }
}
