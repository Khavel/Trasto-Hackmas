#:property PublishAot=false
// A closed-network rehearsal of the published Linux executable. This local server is a fake, not Box.
using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;

const string exe = "/probe/Trasto.Agent";
if (!OperatingSystem.IsLinux() || !File.Exists(exe))
    throw new InvalidOperationException("Run the isolated Linux lab from docs/lookout.md.");

using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(60));
var ct = stop.Token;
string root = "/tmp/trasto";
Directory.CreateDirectory(root);
using var server = new HttpListener();
server.Prefixes.Add("http://sprite.internal:80/");
server.Start();
var clock = Stopwatch.StartNew();
await Run(0, "sample", root);
var catalog = new[] { "night", "again", "terms", "repaired", "steady" }
    .Select((label, index) => (id:((index + 1) * 111111).ToString(),
        data:File.ReadAllBytes(Path.Combine(root, label + ".json"))))
    .ToDictionary(x => x.id, x => x.data);
string config = Path.Combine(root, "lab.json");
var calls = new List<string>();
int status = 200;
int checkedSteps = 0;
var progress = Listen();
Set("222222","333333");
await Check("browse", "no-intent", "none", []);
var ticket = await Check("guard", "still-failing", "show", ["111111", "222222"]);
await Check("guard", "still-failing", "repeat", ["111111", "222222"]);
await Check("ack " + ticket, "acknowledged", "read", []);
await Check("guard", "still-failing", "read", ["111111", "222222"]);
await Check("checkout coffee-es 500", "renewal-increase", "show", ["333333"]);
status = 403;
await Check("guard", "access-denied", "none", ["111111"]);
status = 429;
await Check("checkout coffee-es 500", "retry-later", "none", ["333333"]);
status = 200;
Set("444444","555555");
await Check("guard", "recovered", "withdraw", ["111111", "444444"]);
await Check("checkout coffee-es 500", "no-increase", "withdraw", ["555555"]);
Set("222222","333333");
await Check("guard", "conflicting-night", "none", ["111111", "222222"]);
await Check("checkout coffee-es 500", "conflicting-terms", "none", ["333333"]);
// The new raw-report route is tested against this fake gateway only.
string rawRoot = Path.Combine(root, "reports");
await Run(0, "sample-trx", rawRoot);
config = Path.Combine(rawRoot, "selected.json");
string Report(string slot) => File.ReadAllText(Path.Combine(rawRoot, slot + ".trx"))
    .Replace("<UnitTestResult ", "<UnitTestResult testName=\"private-diagnostic\" ");
void UsePair(string night = "610001", string again = "610002") =>
    File.WriteAllText(config, JsonSerializer.Serialize(new { format="trx", night, again }));
catalog["610001"] = Encoding.UTF8.GetBytes(Report("initial").PadRight(20000));
catalog["610002"] = Encoding.UTF8.GetBytes(Report("latest"));
catalog["610003"] = Encoding.UTF8.GetBytes(Report("fixed"));
catalog["610004"] = Encoding.UTF8.GetBytes(Report("fixed").Replace("d0c0cafe","d0c0caff"));
catalog["610005"] = new byte[2*1024*1024+1];
catalog["610006"] = Encoding.UTF8.GetBytes("<TestRun>");
UsePair();
await Check("browse","no-intent","none",[]);
// Exercise the real 15-second deadline, then temporary gateway errors. The next
// intact report must still be a first alert. No failed read can advance memory.
status = 0;
await Check("guard","interrupted","none",["610001"]);
status = 502;
await Check("guard","http-502","none",["610001"]);
status = 200;
var regression = await Check("guard","new-failure","show",["610001","610002"]);
status = 503;
await Check("guard","http-503","none",["610001"]);
status = 200;
await Check("guard","new-failure","repeat",["610001","610002"]);
await Check("ack " + regression,"acknowledged","read",[]);
await Check("guard","new-failure","read",["610001","610002"]);
UsePair(again:"610004");
await Check("guard","inconclusive-recheck","none",["610001","610004"]);
UsePair(night:"610005");
await Check("guard","too-large","none",["610005"]);
UsePair(night:"610006");
await Check("guard","invalid-document","none",["610006"]);
UsePair();
await Check("guard","new-failure","read",["610001","610002"]);
UsePair(again:"610003");
await Check("guard","recovered","withdraw",["610001","610003"]);
UsePair();
await Check("guard","conflicting-night","none",["610001","610002"]);
// A green first run cannot cause the later report to be silently skipped.
string green = Path.Combine(root,"green");
Directory.CreateDirectory(green);
config = Path.Combine(green,"selected.json");
var earlier = DateTimeOffset.UtcNow.AddMinutes(-42).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'",
    System.Globalization.CultureInfo.InvariantCulture);
var complete = Report("fixed");
string previous = complete.Split("finish=\"")[1].Split('"')[0];
catalog["610007"] = Encoding.UTF8.GetBytes(complete.Replace(previous,earlier));
UsePair("610007");
await Check("guard","new-failure","show",["610007","610002"]);
UsePair("610007","610003");
await Check("guard","all-passed","withdraw",["610007","610003"]);
foreach (string folder in new[]{rawRoot,green})
{
    string saved = File.ReadAllText(Path.Combine(folder,".trasto-box.json"));
    if (saved.Contains("d0c0cafe") || saved.Contains("private-diagnostic") || saved.Contains(".trx") || saved.Contains("\"610007\""))
        throw new InvalidOperationException("Unexpected detail in private memory.");
}
server.Close();
await progress;
Console.WriteLine($"PASS offline Linux only, {checkedSteps} checks, {calls.Count} expected GETs. Elapsed {clock.ElapsedMilliseconds} ms");

void Set(string again, string terms) =>
    File.WriteAllText(config, JsonSerializer.Serialize(new { night="111111", again, terms }));

async Task Listen()
{
    while (server.IsListening)
    {
        HttpListenerContext ctx;
        try { ctx = await server.GetContextAsync().WaitAsync(ct); }
        catch (Exception e) when ((e is ObjectDisposedException or HttpListenerException) && !server.IsListening)
        { break; }
        var request = ctx.Request;
        var id = request.Url!.Segments[^2].TrimEnd('/');
        if (request.HttpMethod != "GET" || !catalog.ContainsKey(id) ||
            request.RawUrl != $"/v1/gateway/box/lab/2.0/files/{id}/content" ||
            request.Headers["Authorization"] != null || request.Headers["Cookie"] != null)
            throw new InvalidOperationException("Unexpected HTTP request");
        calls.Add(id);
        if (status == 0)
        {
            await Task.Delay(TimeSpan.FromSeconds(16), ct);
            ctx.Response.Abort();
            continue;
        }
        ctx.Response.StatusCode = status;
        ctx.Response.Close(status == 200 ? catalog[id] : Encoding.UTF8.GetBytes("private-diagnostic"), false);
    }
}

async Task<string?> Check(string command, string reason, string delivery, string[] ids)
{
    checkedSteps++;
    var since = calls.Count;
    bool unknown = reason is "interrupted" or "http-502" or "http-503" or "access-denied" or "retry-later" or "conflicting-night" or "conflicting-terms" or
        "inconclusive-recheck" or "too-large" or "invalid-document";
    string json = await Run(unknown ? 1 : 0, ["box", config, .. command.Split(' ')]);
    using var data = JsonDocument.Parse(json);
    var result = data.RootElement;
    if (result.GetProperty("reason").GetString() != reason ||
        result.GetProperty("delivery").GetString() != delivery ||
        result.GetProperty("source").GetString() != "box" ||
        result.GetProperty("reads").GetArrayLength() != ids.Length ||
        !calls.Skip(since).SequenceEqual(ids) ||
        result.GetProperty("reads").EnumerateArray().Any(row => row.GetProperty("calls").GetInt32() != 1) ||
        reason == "renewal-increase" && result.GetProperty("price").GetProperty("yearCents").GetInt32() != 22500 ||
        reason == "new-failure" && result.GetProperty("night").GetProperty("changes").GetProperty("regressions").GetInt32() != 1 ||
        json.Contains("d0c0cafe") || json.Contains("testName") || json.Contains("private-diagnostic") || json.Contains("sprite.internal") || json.Contains(root))
        throw new InvalidOperationException("Unexpected evidence.");
    Console.WriteLine($"OK {reason} / {delivery} ({ids.Length} simulated HTTP requests)");
    return result.GetProperty("ticket").GetString();
}

async Task<string> Run(int statusCode, params string[] arguments)
{
    var start = new ProcessStartInfo(exe) { UseShellExecute=false, RedirectStandardOutput=true };
    start.Environment["TRASTO_BOX_GATEWAY"] = "http://sprite.internal/v1/gateway/box/lab";
    foreach (var argument in arguments) start.ArgumentList.Add(argument);
    using var process = Process.Start(start) ?? throw new InvalidOperationException("Cannot run agent.");
    var output = await process.StandardOutput.ReadToEndAsync(ct);
    await process.WaitForExitAsync(ct);
    if (process.ExitCode != statusCode) throw new InvalidOperationException($"Unexpected agent status {process.ExitCode}");
    return output;
}
