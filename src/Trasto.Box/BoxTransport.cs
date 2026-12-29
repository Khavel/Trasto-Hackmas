using System.Net;
using System.Text.RegularExpressions;

namespace Trasto.Box;

// The caller supplies one ID from local configuration. Documents are data, never navigation instructions.
internal sealed class BoxTransport(HttpClient http, string? gateway)
{
    internal const int Limit = 16 * 1024;
    internal const int ReportLimit = 2 * 1024 * 1024;
    internal sealed record Download(byte[]? Bytes, string? Error, int Calls);
    internal static bool ValidId(string? id) => Regex.IsMatch(id ?? "", @"\A[1-9][0-9]{0,19}\z");
    internal static bool ValidGateway(string? value) =>
        Regex.IsMatch(value ?? "", @"\Ahttp://sprite\.internal/v1/gateway/box/[a-zA-Z0-9_-]{1,128}/?\z");

    internal static HttpClient NewClient() => new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        UseProxy = false,
        MaxResponseHeadersLength = 16,
        MaxResponseDrainSize = 0,
        ConnectTimeout = TimeSpan.FromSeconds(5)
    });

    internal async Task<Download> GetAsync(string? id, CancellationToken ct, bool report = false)
    {
        int limit = report ? ReportLimit : Limit;
        int calls = 0;
        Download Error(string message) => new(null, message, calls);
        if (string.IsNullOrWhiteSpace(gateway)) return Error("missing-gateway");
        if (!ValidGateway(gateway) || !ValidId(id)) return Error("invalid-config");

        async Task<Download> Body(HttpResponseMessage reply)
        {
            if (reply.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                return Error("access-denied");
            if (reply.StatusCode == HttpStatusCode.NotFound) return Error("missing-report");
            if (reply.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.Accepted
                || reply.Headers.Contains("Retry-After")) return Error("retry-later");
            // Only temporary failures of a read are eligible for the desktop's bounded retry.
            // Never forward the response body, headers, signed URL or arbitrary status text.
            if ((int)reply.StatusCode is 408 or 500 or 502 or 503 or 504)
                return Error($"http-{(int)reply.StatusCode}");
            if (reply.StatusCode != HttpStatusCode.OK) return Error("unexpected-status");
            var length = reply.Content.Headers.ContentLength;
            if (length > limit) return Error("too-large");
            await using var stream = await reply.Content.ReadAsStreamAsync(ct);
            byte[] buffer = new byte[(int)(length ?? limit) + 1];
            int size = await stream.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream:false, ct);
            if (size > limit) return Error("too-large");
            if (length != null && length != size) return Error("invalid-response");
            return new(buffer[..size], null, calls);
        }
        try
        {
            ct.ThrowIfCancellationRequested();
            var target = $"{gateway.TrimEnd('/')}/2.0/files/{id}/content";
            calls++;
            using var response = await http.GetAsync(target, HttpCompletionOption.ResponseHeadersRead, ct);
            if (response.StatusCode != HttpStatusCode.Found) return await Body(response);
            // The one signed URL, if any, is short-lived. Never print it or transfer headers to it.
            var link = response.Headers.Location;
            if (link is not { IsAbsoluteUri:true, Scheme:"https", IsDefaultPort:true,
                    Host:"dl.boxcloud.com", UserInfo:"", Fragment:"" } ||
                !link.AbsolutePath.StartsWith("/d/", StringComparison.Ordinal))
                return Error("blocked-redirect");
            calls++;
            using var content = await http.GetAsync(link, HttpCompletionOption.ResponseHeadersRead, ct);
            return await Body(content);
        }
        catch (OperationCanceledException) { return Error("interrupted"); }
        catch (FormatException) { return Error("invalid-response"); }
        catch (Exception e) when (e is IOException or HttpRequestException) { return Error("transport-error"); }
    }
}
