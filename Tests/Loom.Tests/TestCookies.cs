using System.Collections.Concurrent;

namespace Loom.Tests;

// Single-origin TestServer only. Preserve the antiforgery cookie across requests.
internal sealed class TestCookies : DelegatingHandler
{
    private readonly ConcurrentDictionary<string, string> cookies = new();

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        if (request.RequestUri?.Host != "localhost")
            throw new InvalidOperationException("The test cookie handler is restricted to localhost.");
        if (!cookies.IsEmpty)
            request.Headers.TryAddWithoutValidation("Cookie", string.Join("; ", cookies.Values));
        var response = await base.SendAsync(request, token);
        if (response.Headers.TryGetValues("Set-Cookie", out var headers))
        {
            foreach (string header in headers)
            {
                var pair = header.Split(';', 2)[0];
                var parts = pair.Split('=', 2);
                if (parts.Length != 2) continue;
                if (parts[1].Length == 0) cookies.TryRemove(parts[0], out _);
                else cookies[parts[0]] = pair;
            }
        }
        return response;
    }
}
