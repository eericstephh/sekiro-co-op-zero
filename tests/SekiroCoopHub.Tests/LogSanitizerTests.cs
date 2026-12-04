using SekiroCoopHub.Core.Utilities;

namespace SekiroCoopHub.Tests;

public sealed class LogSanitizerTests
{
    [Theory]
    [InlineData("password = hunter2", "password=***")]
    [InlineData("Password: hunter2", "Password=***")]
    [InlineData("pwd=abc", "pwd=***")]
    [InlineData("token: 9f8e7d", "token=***")]
    [InlineData("api_key=secret", "api_key=***")]
    public void RedactRemovesAssignmentValues(string input, string expected)
    {
        Assert.Equal(expected, LogSanitizer.Redact(input));
    }

    [Fact]
    public void RedactKeepsUnrelatedText()
    {
        Assert.Equal("hosting through a Steam lobby", LogSanitizer.Redact("hosting through a Steam lobby"));
    }

    [Fact]
    public void RedactPasswordAlsoRemovesTheLiteralPassword()
    {
        var sanitized = LogSanitizer.RedactPassword("Joining with hunter2 at 10.0.0.2", "hunter2");

        Assert.DoesNotContain("hunter2", sanitized);
        Assert.Contains("***", sanitized);
        Assert.Contains("10.0.0.2", sanitized);
    }

    [Fact]
    public void RedactPasswordLeavesShortSecretsAloneToAvoidNoise()
    {
        var sanitized = LogSanitizer.RedactPassword("port 28100", "28");

        Assert.Equal("port 28100", sanitized);
    }

    [Fact]
    public void RedactHandlesNullAndEmptyWithoutThrowing()
    {
        Assert.Equal(string.Empty, LogSanitizer.Redact(null));
        Assert.Equal(string.Empty, LogSanitizer.Redact(string.Empty));
    }
}
