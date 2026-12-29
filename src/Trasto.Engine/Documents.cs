using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Trasto.Decisions;

namespace Trasto.Engine;

// Only these three slots can be requested. Neither a browser event nor Box content controls a URL.
internal enum Slot { Night, Again, Terms }

// SharedFailures is present only on a rerun matched to the first report.
// Legacy reports have no identity information and never imply overlap.
internal sealed record Check(string Lane, int RunNumber, int Total, int Passed, string CompletedUtc,
    [property:JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? SharedFailures = null)
{
    // A selected TRX pair always has a latest run, even if the first one was all green.
    internal bool NeedsLatest => Lane == "trx" || Passed < Total;

    internal bool Valid(DateTimeOffset now) =>
        Lane is "login" or "cart" or "docs" or "suite-1" or "suite-2" or "suite-3" or "trx" &&
        (Lane != "trx" || RunNumber == Wire.ReportNumber(CompletedUtc)) &&
        RunNumber > 0 && Total is > 0 and <= 1_000_000 && Passed >= 0 && Passed <= Total &&
        (SharedFailures is null || SharedFailures >= 0 && SharedFailures <= Total - Passed) &&
        Wire.Fresh(CompletedUtc, now);
}

internal sealed record Batch(int Schema, int BatchNumber, Check[] Checks)
{
    internal bool Valid(DateTimeOffset now) => Schema == 1 && BatchNumber > 0 &&
        Checks is { Length: > 0 and <= 6 } && Checks.All(x => x is not null && x.Valid(now)) &&
        (!Checks.Any(x => x.Lane == "trx") || Checks.Length == 1 &&
            (Checks[0].SharedFailures != null ? BatchNumber < Checks[0].RunNumber : BatchNumber == Checks[0].RunNumber)) &&
        Checks.DistinctBy(x => x.Lane).Count() == Checks.Length;
}

internal sealed record Conditions(int Schema, string Plan, string CheckedUtc, string Text);

// The two document shapes are known at build time. Keep the same strict
// contract when the runtime omits reflection metadata (e.g. the browser).
[JsonSourceGenerationOptions(GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(Batch))]
[JsonSerializable(typeof(Conditions))]
internal sealed partial class EvidenceJson : JsonSerializerContext;

internal static class Wire
{
    internal const int DocumentLimit = 16 * 1024;
    internal static readonly JsonSerializerOptions Strict = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        AllowDuplicateProperties = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        MaxDepth = 8
    };

    internal static readonly EvidenceJson Evidence = new(new JsonSerializerOptions(Strict));

    internal static string Stamp(DateTimeOffset time) =>
        time.UtcDateTime.ToString(NightReport.UtcFormat, CultureInfo.InvariantCulture);

    internal static bool Time(string? value, out DateTimeOffset instant) =>
        DateTimeOffset.TryParseExact(value, NightReport.UtcFormat, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out instant);

    internal static bool Fresh(string? value, DateTimeOffset now) =>
        Time(value, out var time) && time <= now && now - time < TimeSpan.FromDays(1);

    // The raw pair has no trusted build number. Derive a sortable positive value
    // from whole UTC seconds since 2000, and reject dates outside the wire range.
    internal static int ReportNumber(string? stamp)
    {
        if (!Time(stamp, out var time)) return 0;
        long value = time.ToUnixTimeSeconds() - 946_684_800L;
        return value is > 0 and <= int.MaxValue ? (int)value : 0;
    }

    internal static T Read<T>(ReadOnlySpan<byte> document) =>
        JsonSerializer.Deserialize<T>(document, Strict) ?? throw new JsonException();

    internal static async Task<byte[]> ReadFile(string path, CancellationToken ct, int limit = DocumentLimit)
    {
        await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            4096, FileOptions.Asynchronous | FileOptions.SequentialScan);
        long size = file.Length;
        if (size > limit) throw new InvalidDataException();
        byte[] buffer = new byte[(int)size + 1];
        var read = await file.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream:false, ct);
        if (read != size) throw new InvalidDataException();
        return buffer[..read];
    }
}

internal sealed record Document(byte[]? Bytes, string? Error = null, int Calls = 0);
internal interface IShelf
{
    string Source { get; }
    bool PairedTrx => false;
    Task<Document> ReadAsync(Slot slot, CancellationToken ct);
}
