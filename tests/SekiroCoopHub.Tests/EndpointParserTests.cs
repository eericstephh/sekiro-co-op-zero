using System.Net;
using SekiroCoopHub.Core.Models;
using SekiroCoopHub.Core.Utilities;

namespace SekiroCoopHub.Tests;

public sealed class EndpointParserTests
{
    [Fact]
    public void AcceptsBareIpv4AndUsesDefaultPort()
    {
        var result = EndpointParser.Parse("192.168.1.20");
        Assert.True(result.IsValid);
        Assert.Equal("192.168.1.20:28100", result.Normalized);
        Assert.Equal(IPAddress.Parse("192.168.1.20"), result.Endpoint!.Address);
        Assert.Equal(28100, result.Endpoint.Port);
    }

    [Fact]
    public void AcceptsIpv4WithExplicitPort()
    {
        var result = EndpointParser.Parse("10.48.29.216:29100");
        Assert.True(result.IsValid);
        Assert.Equal("10.48.29.216:29100", result.Normalized);
    }

    [Fact]
    public void AcceptsBracketedIpv6()
    {
        var result = EndpointParser.Parse("[::1]:28100");
        Assert.True(result.IsValid);
        Assert.Equal("[::1]:28100", result.Normalized);
    }

    [Theory]
    [InlineData("example.com")]
    [InlineData("http://192.168.1.20")]
    [InlineData("192.168.1.20:80")]
    [InlineData("192.168.1.20:70000")]
    [InlineData("")]
    public void RejectsValuesTheModCannotParse(string value)
    {
        var result = EndpointParser.Parse(value);
        Assert.False(result.IsValid);
        Assert.Null(result.Endpoint);
        Assert.False(string.IsNullOrWhiteSpace(result.Error));
    }

    [Fact]
    public void AcceptsBareIpv6AsIpLiteral()
    {
        var result = EndpointParser.Parse("::1");
        Assert.True(result.IsValid);
        Assert.Equal("[::1]:28100", result.Normalized);
    }

    [Fact]
    public void FormatRoundTripsIpv4AndIpv6()
    {
        var ipv4 = EndpointParser.Parse("10.0.0.4:29000");
        var ipv6 = EndpointParser.Parse("[fd00::1]:28100");
        Assert.Equal(ipv4.Normalized, EndpointParser.Parse(ipv4.Normalized).Normalized);
        Assert.Equal(ipv6.Normalized, EndpointParser.Parse(ipv6.Normalized).Normalized);
        Assert.Equal("10.0.0.4:29000", EndpointParser.Format(IPAddress.Parse("10.0.0.4"), 29000));
        Assert.Equal("[fd00::1]:28100", EndpointParser.Format(IPAddress.Parse("fd00::1"), 28100));
    }

    [Fact]
    public void DefaultPortValidationMatchesLauncherRange()
    {
        Assert.False(EndpointParser.Parse("10.0.0.4", 80).IsValid);
        Assert.True(EndpointParser.Parse("10.0.0.4", 1024).IsValid);
        Assert.True(EndpointParser.Parse("10.0.0.4", 65535).IsValid);
    }
}
