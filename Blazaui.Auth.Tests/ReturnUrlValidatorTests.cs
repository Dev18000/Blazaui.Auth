using Blazaui.Auth.UI.Services;

namespace Blazaui.Auth.Tests;

public class ReturnUrlValidatorTests
{
    private const string BaseUri = "https://localhost:7058/";

    [Theory]
    [InlineData("//evil.com")]
    [InlineData("//evil.com/x")]
    public void Resolve_RejectsProtocolRelativeUrl(string returnUrl)
    {
        var result = Resolve(returnUrl);

        Assert.Equal("/", result);
    }

    [Theory]
    [InlineData(@"/\evil.com")]
    [InlineData(@"/\\evil.com")]
    public void Resolve_StripsBackslashesInsteadOfAllowingThemThrough(string returnUrl)
    {
        var result = Resolve(returnUrl);

        // Backslashes are dropped, not converted to "/" — the candidate must stay a
        // same-origin local path, never resolve to a different host.
        Assert.StartsWith("/", result);
        Assert.DoesNotContain('\\', result);
        AssertSameOrigin(result);
    }

    [Theory]
    [InlineData("%09")] // tab
    [InlineData("%0A")] // line feed
    [InlineData("%0D")] // carriage return
    public void Resolve_StripsControlCharacterFromPercentEncodedCandidate(string encodedControlChar)
    {
        // An attacker hand-crafts a literal, already percent-encoded control character
        // directly in the query string to smuggle it past a naive check — written raw here
        // (not run through Resolve/EscapeDataString again) so it reaches
        // Uri.UnescapeDataString exactly as it would arrive on the wire.
        var result = ReturnUrlValidator.Resolve(
            $"https://localhost:7058/login?returnUrl=/{encodedControlChar}evil.com",
            BaseUri);

        AssertSameOrigin(result);
    }

    [Theory]
    [InlineData("%09")]
    [InlineData("%0A")]
    [InlineData("%0D")]
    public void Resolve_RejectsControlCharacterThatWouldFormADoubleSlash(string encodedControlChar)
    {
        // Decodes to "/\n/evil.com" (etc.) — stripping the control character merges the
        // two slashes into "//evil.com", a protocol-relative URL, which must still be
        // rejected rather than accidentally "repaired" into something that looks local.
        var result = ReturnUrlValidator.Resolve(
            $"https://localhost:7058/login?returnUrl=/{encodedControlChar}/evil.com",
            BaseUri);

        Assert.Equal("/", result);
    }

    [Theory]
    [InlineData("https://evil.com/")]
    [InlineData("http://evil.com/")]
    public void Resolve_RejectsAbsoluteUrl(string returnUrl)
    {
        var result = Resolve(returnUrl);

        Assert.Equal("/", result);
    }

    [Fact]
    public void Resolve_AcceptsPlainLocalPath()
    {
        var result = Resolve("/dashboard?x=1");

        Assert.Equal("/dashboard?x=1", result);
    }

    [Fact]
    public void Resolve_FallsBackToSlash_WhenNoReturnUrlPresent()
    {
        var result = ReturnUrlValidator.Resolve("https://localhost:7058/login", BaseUri);

        Assert.Equal("/", result);
    }

    private static string Resolve(string returnUrl) =>
        ReturnUrlValidator.Resolve($"https://localhost:7058/login?returnUrl={Uri.EscapeDataString(returnUrl)}", BaseUri);

    private static void AssertSameOrigin(string result)
    {
        var baseAbsolute = new Uri(BaseUri);
        var resolved = new Uri(baseAbsolute, result);
        Assert.Equal(baseAbsolute.Host, resolved.Host);
        Assert.Equal(baseAbsolute.Scheme, resolved.Scheme);
    }
}
