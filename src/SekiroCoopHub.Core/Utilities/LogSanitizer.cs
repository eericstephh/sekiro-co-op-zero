using System.Text.RegularExpressions;

namespace SekiroCoopHub.Core.Utilities;

public static partial class LogSanitizer
{
    private static readonly string[] SensitiveKeys =
    {
        "password", "passwd", "pwd", "token", "secret", "apikey", "api_key"
    };

    public static string Redact(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var result = PasswordAssignmentRegex().Replace(text, m => $"{m.Groups[1].Value}=***");
        foreach (var key in SensitiveKeys)
        {
            result = Regex.Replace(
                result,
                $@"(?i)({Regex.Escape(key)})\s*[:=]\s*[^\s,;]+",
                "$1=***");
        }

        return result;
    }

    public static string RedactPassword(string? text, string? password)
    {
        var result = Redact(text);
        if (!string.IsNullOrEmpty(password) && password.Length >= 3)
        {
            result = result.Replace(password, "***", StringComparison.Ordinal);
        }

        return result;
    }

    [GeneratedRegex(@"(?i)(\bpassword)\s*=\s*[^\r\n]*")]
    private static partial Regex PasswordAssignmentRegex();
}
