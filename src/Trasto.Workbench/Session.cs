using System.Text.Json;
using System.Text.Json.Serialization;
using Trasto.Engine;

namespace Trasto.Workbench;

// The in-browser workbench passes bounded choices, never a site URL, file path,
// plain-language prompt or connector credentials. Switching tasks keeps two
// independent read states. A tab reload discards all the synthetic observations.
internal sealed record Input(string Event, string Mode = "normal", int Login = 0, int Cart = 1,
    int First = 500, int Renewal = 2000, bool NewRun = false)
{
    internal bool Valid() => Mode is not null && Event switch
    {
        "guard" => Login is >= 0 and <= 2 && Cart is >= 0 and <= 1 &&
            Mode is "normal" or "missing" or "old" or "other" or "green" or "incomplete",
        "checkout" => First is >= 0 and <= 99_999_999 && Renewal is >= 0 and <= 99_999_999 &&
            Mode is "normal" or "missing" or "old" or "other" or "different-plan",
        "browse" or "read-guard" or "read-price" or "reset" => Mode == "normal",
        _ => false
    };
}

internal sealed record Snapshot(Receipt? Receipt, int Failures, string Guard, string Price,
    int Alerts, int Documents, int Steps, string? Error = null);

[JsonSourceGenerationOptions(GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(Input))]
[JsonSerializable(typeof(Snapshot))]
[JsonSerializable(typeof(PairReport))]
internal sealed partial class WorkbenchJson : JsonSerializerContext;

public sealed class Session
{
    internal static readonly WorkbenchJson Json = new(new JsonSerializerOptions(Wire.Strict));
    const string Source = "workbench";
    static Memory Start() => new(1, Source, null, null);
    readonly SyntheticClock _clock = new();
    readonly Examples _docs = new();
    Memory _memory = Start();
    int _alerts;
    int _documents;
    int _steps;
    int _running;

    public async Task<string> RunAsync(string input)
    {
        string Encode(Snapshot output) => JsonSerializer.Serialize(output, Json.Snapshot);
        if (input is null || input.Length > 512 || Interlocked.Exchange(ref _running, 1) != 0)
            return Encode(Status(error:"invalid-request"));
        try
        {
            Input? request;
            try { request = JsonSerializer.Deserialize(input, Json.Input); }
            catch (JsonException) { return Encode(Status(error:"invalid-request")); }
            if (request?.Valid() != true) return Encode(Status(error:"invalid-request"));
            if (request.Event == "reset")
            {
                _clock.Reset();
                _docs.Reset();
                _memory = Start();
                _steps = _documents = _alerts = 0;
                return Encode(Status());
            }
            if (_steps >= 4096) return Encode(Status(error:"reset-needed"));
            Request? action = request.Event switch
            {
                "read-guard" => _memory.Guard?.Ticket is { } g ? new("ack", g) : null,
                "read-price" => _memory.Checkout?.Ticket is { } p ? new("ack", p) : null,
                "checkout" => new("checkout", FirstCents:request.First),
                _ => new(request.Event)
            };
            if (action is null) return Encode(Status(error:"no-ticket"));
            _clock.Advance();
            var agent = new Lookout(_docs.View(request, _clock.GetUtcNow()), _clock);
            var outcome = await agent.HandleAsync(action, _memory, CancellationToken.None);
            if (!outcome.Next.Valid(Source, _clock.GetUtcNow())) return Encode(Status(error:"invalid-result"));
            _memory = outcome.Next;
            var receipt = outcome.Receipt;
            _steps++;
            _alerts += receipt.Delivery == "show" ? 1 : 0;
            _documents += receipt.Reads.Length;
            // Tickets remain local to the .NET instance. The UI acknowledges only
            // the named topic after processing the preceding result.
            return Encode(Status(receipt with { Ticket = null }));
        }
        finally { Volatile.Write(ref _running, 0); }
    }

    Snapshot Status(Receipt? receipt = null, string? error = null)
    {
        static string Mark(string? ticket, bool? read) => ticket is null ? "none" : read == true ? "read" : "pending";
        var guard = _memory.Guard;
        int failures = guard?.Lanes.Sum(lane => lane.Current.Total - lane.Current.Passed) ?? 0;
        return new(receipt, failures, Mark(guard?.Ticket, guard?.Read), Mark(_memory.Checkout?.Ticket, _memory.Checkout?.Read),
            _alerts, _documents, _steps, error);
    }

    sealed class SyntheticClock : TimeProvider
    {
        static readonly DateTimeOffset Anchor = new(2026, 12, 27, 8, 0, 0, TimeSpan.Zero);
        DateTimeOffset _time = Anchor;
        public override DateTimeOffset GetUtcNow() => _time;
        internal void Advance() => _time = _time.AddSeconds(12);
        internal void Reset() => _time = Anchor;
    }

    internal sealed class Shelf(Func<Slot, Document> read) : IShelf
    {
        public string Source => Session.Source;
        public Task<Document> ReadAsync(Slot slot, CancellationToken ct) => Task.FromResult(read(slot));
    }
}
