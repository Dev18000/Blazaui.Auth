using System.Net.Http.Json;

namespace Blazaui.Auth.Tests;

internal static class TestRequests
{
    public static Task<HttpResponseMessage> PostAsync(HttpClient client, string url, object payload, bool withCsrfHeader = true)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = JsonContent.Create(payload)
        };
        if (withCsrfHeader)
            request.Headers.Add("X-Requested-With", "XMLHttpRequest");
        return client.SendAsync(request);
    }

    public static string UniqueEmail() => $"{Guid.NewGuid():N}@example.com";
}
