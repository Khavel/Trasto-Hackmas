using System.Text.Json;
using System.Xml;
using Trasto.Box;
using Trasto.Decisions;

namespace Trasto.Agent;

// One explicit pair of reports, already present in the chosen store. Never list
// a folder, follow document links, or copy raw reports into the receipt or state.
internal sealed class TrxShelf(IShelf input, TimeProvider clock) : IShelf
{
    TrxSample? first;
    public string Source => input.Source;
    public bool PairedTrx => true;

    public async Task<Document> ReadAsync(Slot slot, CancellationToken ct)
    {
        var before = first;
        first = null;
        if (slot == Slot.Terms) return new(null, "unconfigured");
        if (slot != Slot.Night && (slot != Slot.Again || before is null))
            return new(null, "inconclusive-recheck");
        var doc = await input.ReadAsync(slot, ct);
        if (doc.Bytes is not { } raw) return doc;
        Document Miss(string reason) => new(null, reason, doc.Calls);
        try
        {
            ct.ThrowIfCancellationRequested();
            if (raw.Length > BoxTransport.ReportLimit) return Miss("too-large");
            var now = clock.GetUtcNow();
            using var report = new MemoryStream(raw, writable:false);
            var sample = TrxSample.Read(report, now);
            var counts = sample.Counts;
            string stamp = Wire.Stamp(counts.Finished);
            int run = Wire.ReportNumber(stamp);
            if (run == 0 || !Wire.Fresh(stamp, now)) return Miss("invalid-document");
            int batch = run;
            int? shared = null;
            if (slot == Slot.Night)
            {
                first = sample; // Opaque test IDs live only until the second read in this command.
            }
            else
            {
                batch = Wire.ReportNumber(Wire.Stamp(before!.Counts.Finished));
                if (batch >= run) return Miss("inconclusive-recheck");
                shared = before.Compare(sample).Changes.Persistent;
            }
            ct.ThrowIfCancellationRequested();
            var result = new Batch(1, batch, [new Check("trx", run, counts.Total, counts.Passed, stamp, shared)]);
            return new(JsonSerializer.SerializeToUtf8Bytes(result, Wire.Evidence.Batch), Calls:doc.Calls);
        }
        catch (Exception e) when (e is XmlException or InvalidDataException or NotSupportedException)
        {
            return Miss(slot == Slot.Night ? "invalid-document" : "inconclusive-recheck");
        }
        finally { Array.Clear(raw); }
    }
}
