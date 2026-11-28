using System.Text.Json;
using Blazaui.Auth.Core.Jwt;

namespace Blazaui.Auth.Tests;

public class JwtExpiryCheckerTests
{
    [Fact]
    public void IsExpired_ReturnsTrue_WhenExpClaimIsMissing()
    {
        var payload = Parse("{}");

        Assert.True(JwtExpiryChecker.IsExpired(payload));
    }

    [Theory]
    [InlineData("\"not-a-number\"")]
    [InlineData("null")]
    [InlineData("true")]
    public void IsExpired_ReturnsTrue_WhenExpClaimIsNotANumber(string expJson)
    {
        var payload = Parse($"{{\"exp\": {expJson}}}");

        Assert.True(JwtExpiryChecker.IsExpired(payload));
    }

    [Fact]
    public void IsExpired_ReturnsTrue_WhenExpIsInThePast()
    {
        var past = DateTimeOffset.UtcNow.AddMinutes(-5).ToUnixTimeSeconds();
        var payload = Parse($"{{\"exp\": {past}}}");

        Assert.True(JwtExpiryChecker.IsExpired(payload));
    }

    [Fact]
    public void IsExpired_ReturnsFalse_WhenExpIsInTheFuture()
    {
        var future = DateTimeOffset.UtcNow.AddMinutes(5).ToUnixTimeSeconds();
        var payload = Parse($"{{\"exp\": {future}}}");

        Assert.False(JwtExpiryChecker.IsExpired(payload));
    }

    [Fact]
    public void ParsePayload_DecodesBase64UrlWithoutPadding()
    {
        // "{"sub":"1"}" base64url-encoded without the trailing "=" padding a plain
        // base64 decoder would require.
        var payload = JwtExpiryChecker.ParsePayload("eyJzdWIiOiIxIn0");

        Assert.Equal("1", payload["sub"]!.ToString());
    }

    private static Dictionary<string, object?> Parse(string json) =>
        JsonSerializer.Deserialize<Dictionary<string, object?>>(json)!;
}
