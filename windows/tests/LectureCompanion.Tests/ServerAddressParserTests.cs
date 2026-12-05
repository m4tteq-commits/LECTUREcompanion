using LectureCompanion.Core.Domain;
using Xunit;

namespace LectureCompanion.Tests;

public class ServerAddressParserTests
{
    [Theory]
    [InlineData("192.168.1.134", "https://192.168.1.134", 443, true)]
    [InlineData("https://192.168.1.134:18443", "https://192.168.1.134:18443", 18443, true)]
    [InlineData("lecturecompanion.lan", "https://lecturecompanion.lan", 443, true)]
    [InlineData("http://lecturecompanion.lan:8080/api/v1", "http://lecturecompanion.lan:8080", 8080, false)]
    [InlineData("https://[::1]:18443", "https://[::1]:18443", 18443, true)]
    public void Parses_valid_addresses(string input, string baseUrl, int port, bool secure)
    {
        var result = ServerAddressParser.Parse(input);

        var valid = Assert.IsType<ServerAddressResult.Valid>(result);
        Assert.Equal(baseUrl, valid.BaseUrl);
        Assert.Equal(port, valid.Port);
        Assert.Equal(secure, valid.Secure);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("host:notaport")]
    [InlineData("host:70000")]
    [InlineData("0.0.0.0")]
    [InlineData("::")]
    [InlineData("ftp://lecturecompanion.lan")]
    [InlineData("https://user@lecturecompanion.lan")]
    [InlineData("https://lecturecompanion.lan?token=test")]
    [InlineData("https://lecturecompanion.lan#fragment")]
    [InlineData("bad host")]
    public void Rejects_invalid_addresses(string input)
    {
        Assert.IsType<ServerAddressResult.Invalid>(ServerAddressParser.Parse(input));
    }
}
