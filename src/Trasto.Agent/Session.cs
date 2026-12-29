using System.Text.Json;

namespace Trasto.Agent;

internal sealed class Session(string root, IShelf shelf, TimeProvider clock)
{
    internal static Receipt Failure(string source, string action, string reason, DateTimeOffset now) =>
        new(1, source, action, Wire.Stamp(now), "unknown", reason, "none", null, []);

    internal async Task<Receipt> RunAsync(Request request, CancellationToken ct)
    {
        var path = Path.Combine(root, ".trasto-" + shelf.Source + ".json");
        Receipt Unavailable(string reason) => Failure(shelf.Source, request.Event, reason, clock.GetUtcNow());
        var agent = new Lookout(shelf, clock);
        var empty = new Memory(1, shelf.Source, null, null);
        // No filesystem, connector or ticket for mere browsing.
        if (request.Event == "browse") return (await agent.HandleAsync(request, empty, ct)).Receipt;
        try
        {
            using var lease = Lock(path + ".lock");
            if (lease is null) return Unavailable("busy");
            Memory prior;
            try { prior = Wire.Read<Memory>(await Wire.ReadFile(path, ct)); }
            catch (FileNotFoundException) { prior = empty; }
            catch (Exception e) when (e is InvalidDataException or JsonException)
            { return Unavailable("invalid-memory"); }

            var result = await agent.HandleAsync(request, prior, ct);
            if (result.Next != prior)
            {
                if (!result.Next.Valid(shelf.Source, clock.GetUtcNow())) return Unavailable("invalid-memory");
                await SaveAsync(path, result.Next, ct);
            }
            return result.Receipt;
        }
        catch (OperationCanceledException) { return Unavailable("interrupted"); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        { return Unavailable("storage-error"); }
    }

    static FileStream? Lock(string path)
    {
        // Keep the lock inode stable across replacements of the data file.
        try { return new(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException) { return null; }
    }

    static async Task SaveAsync(string path, Memory memory, CancellationToken ct)
    {
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                await JsonSerializer.SerializeAsync(file, memory, Wire.Strict, ct);
                file.Flush(flushToDisk:true);
            }
            ct.ThrowIfCancellationRequested();
            File.Move(temporary, path, overwrite:true);
        }
        finally { File.Delete(temporary); }
    }
}
