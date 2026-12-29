using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Trasto.Box;

namespace Trasto.Agent;

internal sealed record Shelf(string? Night = null, string? Again = null, string? Terms = null,
    [property:JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Format = null)
{
    internal bool Trx => Format == "trx";
    internal string? this[Slot slot] => slot switch
    {
        Slot.Night => Night,
        Slot.Again => Again,
        Slot.Terms => Terms,
        _ => throw new ArgumentOutOfRangeException(nameof(slot))
    };

    internal bool Valid(bool box)
    {
        if (Format is not (null or "trx") || Trx && (Night is null || Again is null || Terms != null))
            return false;
        string[] entries = new[] { Night, Again, Terms }.OfType<string>().ToArray();
        return (Night is not null || Terms is not null) && (Night is not null || Again is null) &&
            entries.Distinct().Count() == entries.Length && entries.All(value => box
            ? BoxTransport.ValidId(value)
            : Regex.IsMatch(value ?? "", Trx ? @"\A[a-z][a-z0-9-]{0,40}\.trx\z" : @"\A[a-z][a-z0-9-]{0,40}\.json\z"));
    }

    internal IShelf Open(string root, BoxTransport? transport, TimeProvider clock)
    {
        if (!Valid(transport != null)) throw new InvalidDataException();
        IShelf raw = transport == null ? new ReplayShelf(root, this) : new BoxShelf(this, transport);
        return Trx ? new TrxShelf(raw, clock) : raw;
    }
}

internal sealed class BoxShelf(Shelf shelf, BoxTransport transport) : IShelf
{
    public string Source => "box";
    public async Task<Document> ReadAsync(Slot slot, CancellationToken ct)
    {
        if (shelf[slot] is not { } target) return new(null, "unconfigured");
        var result = await transport.GetAsync(target, ct, report:shelf.Trx);
        return new(result.Bytes, result.Error, result.Calls);
    }
}

internal sealed class ReplayShelf(string root, Shelf shelf) : IShelf
{
    public string Source => "replay";
    public async Task<Document> ReadAsync(Slot slot, CancellationToken ct)
    {
        if (shelf[slot] is not { } target) return new(null, "unconfigured");
        try
        {
            var path = Path.Combine(root, target);
            if ((File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                return new(null, "invalid-document");
            return new(await Wire.ReadFile(path, ct, shelf.Trx ? BoxTransport.ReportLimit : Wire.DocumentLimit));
        }
        catch (InvalidDataException) { return new(null, "too-large"); }
        catch (IOException) { return new(null, "missing-report"); }
        catch (UnauthorizedAccessException) { return new(null, "access-denied"); }
    }
}
