using System.Text.Json;
using Trasto.Decisions;

namespace Trasto.Agent;

internal static class Samples
{
    // Five independent synthetic documents. All observations are in the past, even when generated for a live test.
    internal static Dictionary<string, object> Documents(DateTimeOffset now)
    {
        string At(int minutesAgo) => Wire.Stamp(now.AddMinutes(-minutesAgo));
        Check Login(int run, int passed, int minutes) => new("login", run, 40, passed, At(minutes));
        Check Cart(int run, int passed, int minutes) => new("cart", run, 18, passed, At(minutes));
        Conditions Price(int price, int minutes) => new(1, Request.Plan, At(minutes),
            $"Plan Café · 5 € el primer mes. Desde el segundo mes, {price} € al mes. España · IVA incluido · Nuevas altas.");
        return new()
        {
            ["night.json"] = new Batch(1, 27, [
                Login(41, 38, 192), Cart(44, 17, 143), new("docs", 16, 8, 8, At(130))]),
            ["again.json"] = new Batch(1, 27, [Login(42, 40, 52), Cart(45, 17, 43)]),
            ["repaired.json"] = new Batch(1, 27, [Login(42, 40, 52), Cart(46, 18, 8)]),
            ["terms.json"] = Price(20, 25),
            ["steady.json"] = Price(5, 6)
        };
    }

    // A separate shelf means this demonstration cannot overwrite the JSON agent's memory.
    internal static void WriteReports(string directory, DateTimeOffset now)
    {
        Directory.CreateDirectory(directory);
        if (Directory.EnumerateFileSystemEntries(directory).Any()) throw new IOException();
        void Store(string name, byte[] bytes)
        {
            using var output = new FileStream(Path.Combine(directory, name), FileMode.CreateNew, FileAccess.Write);
            output.Write(bytes);
        }
        var (first, latest) = TrxExample.Make(now.AddMinutes(-8));
        Store("initial.trx", first);
        Store("latest.trx", latest);
        Store("fixed.trx", TrxExample.Make(now,0).Retry);
        var shelf = new Shelf("initial.trx", "latest.trx", Format:"trx");
        Store("fixed.json", JsonSerializer.SerializeToUtf8Bytes(shelf with { Again="fixed.trx" }, Wire.Strict));
        Store("shelf.json", JsonSerializer.SerializeToUtf8Bytes(shelf, Wire.Strict));
    }

    internal static void Write(string directory, DateTimeOffset now)
    {
        Directory.CreateDirectory(directory);
        if (Directory.EnumerateFileSystemEntries(directory).Any()) throw new IOException();
        void Store(string name, object value)
        {
            using var output = new FileStream(Path.Combine(directory, name), FileMode.CreateNew, FileAccess.Write);
            JsonSerializer.Serialize(output, value, Wire.Strict);
        }
        foreach (var (name, value) in Documents(now)) Store(name, value);
        var shelf = new Shelf("night.json", "again.json", "terms.json");
        Store("shelf.json", shelf);
        Store("repaired-shelf.json", shelf with { Again = "repaired.json" });
        Store("steady-shelf.json", shelf with { Terms = "steady.json" });
    }
}
