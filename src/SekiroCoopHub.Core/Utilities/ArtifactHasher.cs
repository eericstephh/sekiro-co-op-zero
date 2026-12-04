using System.Security.Cryptography;

namespace SekiroCoopHub.Core.Utilities;

public static class ArtifactHasher
{
    public static string Sha256File(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }
}
