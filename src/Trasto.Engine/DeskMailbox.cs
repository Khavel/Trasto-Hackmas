using System.Text.Json;

namespace Trasto.Engine;

// One private folder per desk. Four fixed slots, atomic replacement and the same
// per-slot lock for the producer, acknowledgement and popup reservation.
internal sealed class DeskMailbox(string directory)
{
    internal static readonly string[] Names = [
        "box-guard.local.json", "box-checkout.local.json", "replay-guard.local.json", "replay-checkout.local.json"
    ];

    internal void Ensure()
    {
        if ((Directory.CreateDirectory(directory).Attributes & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException();
    }

    string PathFor(string name)
    {
        if (!Names.Contains(name, StringComparer.Ordinal) ||
            (File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException();
        return Path.Combine(directory, name);
    }

    DeskRecord? Read(string name)
    {
        string path = PathFor(name);
        try
        {
            if ((File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                throw new InvalidDataException();
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            Span<byte> data = stackalloc byte[Wire.DocumentLimit + 1];
            int length = file.ReadAtLeast(data, data.Length, throwOnEndOfStream:false);
            if (length == data.Length) throw new InvalidDataException();
            var value = Wire.Read<DeskRecord>(data[..length]);
            if (!value.Valid() || value.FileName != name) throw new InvalidDataException();
            return value;
        }
        catch (FileNotFoundException) { return null; }
    }

    internal DeskRecord[] List(DateTimeOffset now, out bool incomplete)
    {
        var items = new List<DeskRecord>();
        incomplete = false;
        foreach (var name in Names)
        {
            try
            {
                if (Read(name) is { } item && item.Fresh(now)) items.Add(item);
            }
            catch (Exception e) when (StorageFault(e)) { incomplete = true; }
        }
        return items.OrderByDescending(x => x.Pending)
            .ThenByDescending(x => x.ObservedUtc, StringComparer.Ordinal).ToArray();
    }

    internal static bool StorageFault(Exception e) => e is IOException or InvalidDataException or
        UnauthorizedAccessException or JsonException or ArgumentException or NotSupportedException;

    static FileStream Lease(string path)
    {
        string name = path + ".lock";
        if (File.Exists(name) && (File.GetAttributes(name) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException();
        return new FileStream(name, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }

    static void Write(string path, DeskRecord item)
    {
        if (!item.Valid()) throw new InvalidDataException();
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            try
            {
                JsonSerializer.Serialize(stream, item, Wire.Strict);
                stream.Flush(flushToDisk:true);
            }
            catch
            {
                stream.Dispose();
                File.Delete(temp);
                throw;
            }
        }
        try { File.Move(temp, path, overwrite:true); }
        finally { File.Delete(temp); }
    }

    internal DeskRecord Deliver(Receipt receipt, DateTimeOffset now)
    {
        var incoming = DeskRecord.From(receipt, now);
        Ensure();
        string path = PathFor(incoming.FileName);
        using var exclusive = Lease(path);
        var previous = Read(incoming.FileName);
        var result = incoming.Merge(previous, now);
        Write(path, result);
        return result;
    }

    // Reserved means "the animation was offered", not "the user read it".
    // Require a ticket AND a timestamp so a click can never consume a newer notice.
    internal bool TryMark(DeskRecord expected, bool seen, DateTimeOffset now)
    {
        try
        {
            if (!expected.Valid() || !expected.Pending) return false;
            string path = PathFor(expected.FileName);
            using var exclusive = Lease(path);
            if (Read(expected.FileName) is not { Pending:true } current || !current.Fresh(now) ||
                current.Ticket != expected.Ticket || current.ObservedUtc != expected.ObservedUtc ||
                !seen && current.Announced) return false;
            Write(path, seen ? current.MarkSeen() : current with { Announced = true });
            return true;
        }
        catch (Exception e) when (StorageFault(e)) { return false; }
    }

    internal static async Task<Receipt> Input(Stream stream, CancellationToken token)
    {
        var buffer = new byte[Wire.DocumentLimit + 1];
        int length = await stream.ReadAtLeastAsync(buffer, buffer.Length, false, token);
        if (length == buffer.Length || length == 0) throw new InvalidDataException();
        return Wire.Read<Receipt>(buffer.AsSpan(0, length));
    }
}
