using System.Text.Json;
using System.Xml;
using Trasto.Agent;
using Trasto.Box;

return await MainAsync(args);

static async Task<int> MainAsync(string[] args)
{
    const string usage = """
        Trasto.Agent sample EMPTY_DIRECTORY
        Trasto.Agent sample-trx EMPTY_DIRECTORY
        Trasto.Agent deliver-box-guard RECEIPTS_DIRECTORY  (one Box guard receipt from a private Sprite on stdin)
        Trasto.Agent deliver RECEIPTS_DIRECTORY  (one guard or checkout JSON receipt on stdin)
        Trasto.Agent pair NEW_DIRECTORY BATCH FIRST_RUN FIRST.trx RETRY_RUN RETRY.trx [extra suites of four arguments]
        For a green first run, supply - - instead of a retry. At most three suites.
        Trasto.Agent replay|box SHELF.json guard|browse
        For two complete test reports, set format to "trx" in a dedicated shelf with night and again.
        Trasto.Agent replay|box SHELF.json checkout coffee-es 500
        Trasto.Agent replay|box SHELF.json ack TICKET
        """;
    var clock = TimeProvider.System;
    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
    if (args is ["overnight"])return await OvernightFeed.Receive(clock,deadline.Token);
    if (args is ["deliver" or "deliver-box-guard", var inbox])
    {
        try
        {
            var raw = await DeskMailbox.Input(Console.OpenStandardInput(), deadline.Token);
            if(args[0]=="deliver-box-guard" && raw is not { Source:"box", Event:"guard" })
                throw new InvalidDataException();
            var notice = new DeskMailbox(inbox).Deliver(raw, clock.GetUtcNow());
            Console.Error.WriteLine($"Delivered {notice.Topic} from {notice.Source} to the local desk.");
            return 0;
        }
        catch (Exception e) when (DeskMailbox.StorageFault(e) || e is OperationCanceledException)
        {
            Console.Error.WriteLine("No update. Check that the input is a single fresh, consistent guard or checkout " +
                "receipt and the local directory is available.");
            return 1;
        }
    }

    if (args is ["sample" or "sample-trx", var directory])
    {
        try
        {
            if (args[0] == "sample-trx") Samples.WriteReports(directory, clock.GetUtcNow());
            else Samples.Write(directory, clock.GetUtcNow());
            return 0;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        { Console.Error.WriteLine("Choose an empty writable sample directory."); return 2; }
    }

    if (args is ["pair", var destination, .. var inputs])
    {
        try
        {
            var redacted = Pairing.Read(inputs, clock.GetUtcNow());
            redacted.Write(destination);
            Console.Error.WriteLine("Only counts, opaque suite slots, run numbers and times were saved locally.");
            return 0;
        }
        catch (ArgumentException) { Console.Error.WriteLine(usage); return 2; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException
            or XmlException or NotSupportedException)
        {
            Console.Error.WriteLine("Could not verify the TRX pair or create a fresh output directory. " +
                "Check run order, test IDs, the 24-hour window and the presence of a rerun only for failed suites.");
            return 1;
        }
    }

    if (args is not [("box" or "replay"), var config, .. var tail] || Request.Parse(tail) is not { } request)
    { Console.Error.WriteLine(usage); return 2; }

    bool box = args[0] == "box";
    Receipt receipt;
    using var client = box ? BoxTransport.NewClient() : null;
    try
    {
        var path = Path.GetFullPath(config);
        var root = Path.GetDirectoryName(path) ?? throw new ArgumentException();
        var shelf = Wire.Read<Shelf>(await Wire.ReadFile(path, deadline.Token));
        var transport = box ? new BoxTransport(client!, Environment.GetEnvironmentVariable("TRASTO_BOX_GATEWAY")) : null;
        IShelf source = shelf.Open(root, transport, clock);
        receipt = await new Session(root, source, clock).RunAsync(request, deadline.Token);
    }
    catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or
        JsonException or InvalidDataException or OperationCanceledException or NotSupportedException)
    {
        receipt = Session.Failure(args[0], request.Event, e is OperationCanceledException
            ? "interrupted" : "invalid-config", clock.GetUtcNow());
    }
    Console.WriteLine(JsonSerializer.Serialize(receipt, Wire.Strict));
    return receipt.State == "unknown" ? 1 : 0;
}
