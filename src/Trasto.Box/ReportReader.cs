using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Trasto.Decisions;

namespace Trasto.Box;

internal static class ReportReader
{
    const int MaxBytes = BoxTransport.Limit;
    static readonly JsonSerializerOptions Schema = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        AllowDuplicateProperties = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 2,
        RespectRequiredConstructorParameters = true
    };

    static bool Timestamp(string? input, out DateTimeOffset instant) =>
        DateTimeOffset.TryParseExact(input, NightReport.UtcFormat, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out instant);

    static Decision Unknown(string reason) => new("unknown", reason);

    // Explicit isolated control. Never a fallback for a failed connection.
    internal static async Task<Decision> CheckInputAsync(Stream input, string? lastSeenUtc,
        TimeProvider clock, CancellationToken ct)
    {
        if (!Timestamp(lastSeenUtc, out var seen) || seen > clock.GetUtcNow())
            return Unknown("invalid-config");
        try { return await ReadBodyAsync(input, seen, clock, "stdin", ct); }
        catch (OperationCanceledException) { return Unknown("interrupted"); }
        catch (JsonException) { return Unknown("invalid-report"); }
        catch (IOException) { return Unknown("input-error"); }
    }

    // Input comes from a trusted launcher, never from a browser event or the model.
    internal static async Task<Decision> ReadAsync(HttpClient client, string? gateway, string? fileId,
        string? lastSeenUtc, TimeProvider clock, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(gateway)) return Unknown("missing-gateway");
        if (!Timestamp(lastSeenUtc, out var seen) || seen > clock.GetUtcNow())
            return Unknown("invalid-config");
        var download = await new BoxTransport(client, gateway).GetAsync(fileId, ct);
        if (download.Bytes is null) return Unknown(download.Error ?? "transport-error");
        using var buffer = new MemoryStream(download.Bytes, writable:false);
        try { return await ReadBodyAsync(buffer, seen, clock, "box", ct); }
        catch (OperationCanceledException) { return Unknown("interrupted"); }
        catch (JsonException) { return Unknown("invalid-report"); }
    }

    static async Task<Decision> ReadBodyAsync(Stream stream, DateTimeOffset seen, TimeProvider clock,
        string source, CancellationToken ct)
    {
        byte[] buffer = new byte[MaxBytes + 1];
        var size = await stream.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, ct);
        if (size > MaxBytes) return Unknown("too-large");
        var report = JsonSerializer.Deserialize<NightReport>(buffer.AsSpan(0, size), Schema);
        if (report is not { RunNumber: > 0 } || !Timestamp(report.CompletedUtc, out var completed))
            return Unknown("invalid-report");
        return Policy.CatchUp(new(report.Total, report.Passed, completed, $"{source}:tests#run-{report.RunNumber}"),
            seen, clock.GetUtcNow());
    }
}
