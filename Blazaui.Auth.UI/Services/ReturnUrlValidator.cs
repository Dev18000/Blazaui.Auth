using System.Text;

namespace Blazaui.Auth.UI.Services;

// Pulled out of AuthPage as plain static logic (no NavigationManager dependency) so it can
// be unit tested directly. Only a same-app local path is ever accepted — "//evil.com" and
// "/\evil.com" both get browser-interpreted as protocol-relative URLs, so a naive "starts
// with /" check would let an attacker-controlled returnUrl redirect off this site after login.
public static class ReturnUrlValidator
{
    public static string Resolve(string currentUri, string baseUri)
    {
        var query = new Uri(currentUri).Query;
        foreach (var pair in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = pair.Split('=', 2);
            if (parts.Length != 2 || parts[0] != "returnUrl")
                continue;

            var candidate = Sanitize(Uri.UnescapeDataString(parts[1]));
            if (IsSafeLocalPath(candidate, baseUri))
                return candidate;
        }

        return "/";
    }

    // Control characters (e.g. a tab from "%09"), whitespace and backslashes are dropped
    // before the path is judged "local" — browsers normalize/ignore them when resolving a
    // URL, so a candidate that only looks safe after that normalization must be rejected
    // on the same terms the browser will actually use.
    private static string Sanitize(string candidate)
    {
        var builder = new StringBuilder(candidate.Length);
        foreach (var c in candidate)
        {
            if (char.IsControl(c) || char.IsWhiteSpace(c) || c == '\\')
                continue;
            builder.Append(c);
        }
        return builder.ToString();
    }

    private static bool IsSafeLocalPath(string candidate, string baseUri)
    {
        if (candidate.Length == 0 || candidate[0] != '/' || candidate.StartsWith("//"))
            return false;

        Uri absolute;
        try
        {
            // Mirrors NavigationManager.ToAbsoluteUri(), which resolves the same way —
            // kept as a plain Uri combination here so this stays testable without a
            // NavigationManager instance.
            absolute = new Uri(new Uri(baseUri), candidate);
        }
        catch (FormatException)
        {
            return false;
        }

        var baseAbsolute = new Uri(baseUri);
        return absolute.Scheme == baseAbsolute.Scheme
            && absolute.Host == baseAbsolute.Host
            && absolute.Port == baseAbsolute.Port
            && absolute.AbsolutePath.StartsWith(baseAbsolute.AbsolutePath, StringComparison.Ordinal);
    }
}
