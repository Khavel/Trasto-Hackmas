using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Xml;
using Trasto.Local;
using Trasto.Decisions;

try
{
    switch (args)
    {
        case ["digest", "codex" or "claude"]:
            return SessionInbox.Relay(Console.OpenStandardInput(), args[1]=="codex" ? Agent.Codex : Agent.Claude,
                Path.Combine(AppContext.BaseDirectory, "Agentes"), null, digest:true);
        case ["session", "codex", var scope] when Guid.TryParseExact(scope, "D", out var filter):
            return SessionInbox.Relay(Console.OpenStandardInput(), Agent.Codex, Path.Combine(AppContext.BaseDirectory, "Agentes"), filter);
        case ["session", "claude" or "codex"]:
            return SessionInbox.Relay(Console.OpenStandardInput(), args[1] == "claude" ? Agent.Claude : Agent.Codex,
                Path.Combine(AppContext.BaseDirectory, "Agentes"), null);
        case ["events" or "hook", "claude" or "codex"]:
            return AgentSignal.Relay(args[1] == "claude" ? Agent.Claude : Agent.Codex,
                args[0] == "hook", Console.OpenStandardInput(), Path.Combine(AppContext.BaseDirectory, "Agentes"));
        case ["night", var run, var path] when int.TryParse(run, NumberStyles.None,
            CultureInfo.InvariantCulture, out int number) && number > 0:
            using (var file = File.OpenRead(path))
            {
                var report = TrxExporter.Read(file, number, DateTimeOffset.UtcNow);
                WriteJson(report);
                return 0;
            }
        case ["price", "browse" or "checkout", var directory]:
            var now = DateTimeOffset.UtcNow;
            var result = PriceCheck.Inspect(args[1] == "checkout",
                () => ReadText(Path.Combine(directory, "offer.txt")),
                () => ReadSnapshot(Path.Combine(directory, "conditions.txt"), now), now);
            WriteJson(result);
            if (result.Message != null) Console.Error.WriteLine(result.Message);
            return result.Decision.State == "unknown" ? 1 : 0;
        default:
            Console.Error.WriteLine("Trasto.Local night <número> <informe.trx> | price <browse|checkout> <carpeta> | <hook|events|session> <claude|codex>");
            return 2;
    }
}
catch (Exception ex) when (ex is IOException or InvalidDataException or XmlException
    or UnauthorizedAccessException or ArgumentException or NotSupportedException)
{
    Console.Error.WriteLine("No he podido validar la entrada local. No hay un resultado fiable.");
    return 1;
}

// Do not mix diagnostics or a UTF-8 byte order mark into the report consumed by Trasto.Box.
static void WriteJson<T>(T value)
{
    using var output = Console.OpenStandardOutput();
    JsonSerializer.Serialize(output, value, JsonSerializerOptions.Web);
    output.WriteByte((byte)'\n');
}

static string ReadText(string path)
{
    using var file = File.OpenRead(path);
    var buffer = new byte[4097];
    int length = file.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
    if (length == buffer.Length) throw new InvalidDataException();
    return new UTF8Encoding(false, true).GetString(buffer, 0, length);
}

static Snapshot? ReadSnapshot(string path, DateTimeOffset now)
{
    // Offline rehearsal only. Reading the sample now does not attest to a live web price.
    try { return new(ReadText(path), now); }
    catch (FileNotFoundException) { return null; }
}
