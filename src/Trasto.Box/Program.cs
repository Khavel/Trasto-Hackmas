using System.Text.Json;
using Trasto.Box;

using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
var lastSeen = Environment.GetEnvironmentVariable("TRASTO_LAST_SEEN_UTC");
if (args is ["--check-stdin"])
{
    var check = await ReportReader.CheckInputAsync(Console.OpenStandardInput(), lastSeen,
        TimeProvider.System, timeout.Token);
    Console.WriteLine(JsonSerializer.Serialize(new { input = "stdin", decision = check }, JsonSerializerOptions.Web));
    return check.State == "unknown" ? 1 : 0;
}
if (args.Length != 0) return 2;

using var http = BoxTransport.NewClient();

var result = await ReportReader.ReadAsync(http,
    Environment.GetEnvironmentVariable("TRASTO_BOX_GATEWAY"),
    Environment.GetEnvironmentVariable("TRASTO_BOX_FILE_ID"),
    lastSeen,
    TimeProvider.System, timeout.Token);

Console.WriteLine(JsonSerializer.Serialize(result, JsonSerializerOptions.Web));
return result.State == "unknown" ? 1 : 0;
