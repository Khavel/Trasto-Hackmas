using System.Text.Json;
using System.Text.Json.Serialization;

namespace Trasto.Local;

// This is an activity indicator, not a success or test result. Keep the latest event per identified session.
internal enum Agent { Claude, Codex }
internal enum Activity { Started, Waiting, Finished, Failed, Interrupted, Approved, Declined }
internal sealed record AgentSignal(Agent Agent, Activity State, DateTimeOffset At, Guid? Session = null,
    string? Title = null, string? Group = null)
{
    internal static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        AllowDuplicateProperties = false,
        Converters = { new JsonStringEnumConverter<Agent>(allowIntegerValues: false),
            new JsonStringEnumConverter<Activity>(allowIntegerValues: false) }
    };

    internal static Activity? Parse(Agent source, bool hook, ReadOnlyMemory<byte> line, Action<Guid>? identify = null)
    {
        using var json = JsonDocument.Parse(line, new JsonDocumentOptions { MaxDepth = 48, AllowDuplicateProperties = false });
        var root = json.RootElement;
        if (root.ValueKind != JsonValueKind.Object) return null;
        string? Field(string key) => root.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() : null;
        if (hook) return Field("hook_event_name") switch
        {
            "UserPromptSubmit" => Activity.Started,
            "Notification" when source == Agent.Claude && Field("notification_type") == "permission_prompt"
                => Activity.Waiting,
            "PermissionRequest" when source is Agent.Codex or Agent.Claude => Activity.Waiting,
            "Stop" => Activity.Finished,
            "StopFailure" when source == Agent.Claude => Activity.Failed,
            "Interrupt" => Activity.Interrupted,
            _ => null
        };
        string? type = Field("type");
        if (identify != null && ((source == Agent.Codex && type == "thread.started") ||
            (source == Agent.Claude && type == "system" && Field("subtype") == "init")) &&
            Guid.TryParseExact(Field(source == Agent.Codex ? "thread_id" : "session_id"), "D", out var id)
            && id != Guid.Empty) identify(id);
        return (source, type) switch
        {
            (Agent.Codex, "turn.started") => Activity.Started,
            (Agent.Codex, "turn.completed") => Activity.Finished,
            (Agent.Codex, "turn.failed") => Activity.Failed,
            (Agent.Claude, "system") when Field("subtype") == "init" => Activity.Started,
            (Agent.Claude, "result") when root.TryGetProperty("is_error", out var error)
                => error.ValueKind switch
                {
                    JsonValueKind.True => Activity.Failed,
                    JsonValueKind.False when Field("subtype") == "success" => Activity.Finished,
                    _ => null
                },
            _ => null
        };
    }

    // Hook input is one object, even when pretty-printed. CLI streams are JSON Lines.
    // Large messages are discarded up to the next delimiter, not appended to an unbounded string.
    internal static void Consume(Stream input, Agent source, bool hook, Action<Activity> emit, Action<Guid>? identify = null)
    {
        const int limit = 1024 * 1024;
        byte[] chunk = new byte[8192];
        using var pending = new MemoryStream();
        bool oversized = false;
        void Flush()
        {
            if (!oversized && pending.Length > 0)
            {
                Activity? state = null;
                try { state = Parse(source, hook, pending.GetBuffer().AsMemory(0, (int)pending.Length), identify); }
                catch (JsonException) { }
                catch (InvalidOperationException) { }
                if (state.HasValue) emit(state.Value);
            }
            pending.SetLength(0);
            oversized = false;
        }
        int count;
        while ((count = input.Read(chunk)) > 0)
        {
            int offset = 0;
            while (offset < count)
            {
                int newline = hook ? -1 : Array.IndexOf(chunk, (byte)'\n', offset, count - offset);
                int end = newline < 0 ? count : newline;
                if (pending.Length + end - offset > limit) oversized = true;
                if (!oversized) pending.Write(chunk, offset, end - offset);
                if (newline >= 0) Flush();
                offset = end + 1;
            }
        }
        Flush();
    }

    internal static int Relay(Agent source, bool hook, Stream input, string folder)
    {
        int count = 0;
        Guid? session = null;
        try
        {
            Consume(input, source, hook, activity =>
            {
                var value = new AgentSignal(source, activity, DateTimeOffset.UtcNow, session);
                value.Save(folder);
                count++;
                if (!hook) Console.WriteLine($"{source} {activity}");
            }, id => session = id);
            if (session != null) SessionInbox.Recent(folder, DateTimeOffset.UtcNow, prune: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            if (!hook) return 1;
        }
        // Never block a turn, answer an approval request or add context to the agent.
        if (hook) { Console.WriteLine("{}"); return 0; }
        return count == 0 ? 1 : 0;
    }

    internal static FileSystemWatcher Watch(string folder, Action changed, Action failed)
    {
        if (Directory.CreateDirectory(folder).LinkTarget != null) throw new InvalidDataException();
        void Changed(object sender, FileSystemEventArgs e)
        {
            if (SessionInbox.IsSignal(e.Name)) changed();
        }
        var watcher = new FileSystemWatcher(folder, "*.json")
        {
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size
        };
        watcher.Created += Changed;
        watcher.Changed += Changed;
        watcher.Renamed += Changed;
        watcher.Deleted += Changed;
        watcher.Error += (_, _) => failed();
        try { watcher.EnableRaisingEvents = true; return watcher; }
        catch { watcher.Dispose(); throw; }
    }

    internal void Save(string folder)
    {
        if (Directory.CreateDirectory(folder).LinkTarget != null) throw new InvalidDataException();
        string path = Path.Combine(folder, FileName);
        string temp = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                JsonSerializer.Serialize(stream, this, Options);
            File.Move(temp, path, true);
        }
        finally { File.Delete(temp); }
    }

    internal string FileName => Session is Guid id ? $"{Agent}-{id:N}.json" : $"{Agent}.json";

    internal static AgentSignal? Read(string folder, Agent source, DateTimeOffset now) =>
        ReadFile(Path.Combine(folder, source + ".json"), now);

    internal static AgentSignal? ReadFile(string path, DateTimeOffset now)
    {
        try
        {
            var file = new FileInfo(path);
            if (file.Directory!.LinkTarget != null || !file.Exists || file.LinkTarget != null || file.Length > 2048)
                return null;
            using var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            Span<byte> bytes = stackalloc byte[2049];
            int length = stream.ReadAtLeast(bytes, bytes.Length, false);
            if (length > 2048) return null;
            var result = JsonSerializer.Deserialize<AgentSignal>(bytes[..length], Options);
            return result is not null && result.FileName == file.Name && Enum.IsDefined(result.Agent) && Enum.IsDefined(result.State) && result.State is not (Activity.Approved or Activity.Declined)
                && result.Session != Guid.Empty && SessionInbox.Valid(result.Title) && SessionInbox.Valid(result.Group)
                && result.At <= now && now - result.At < TimeSpan.FromDays(1) ? result : null;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) { return null; }
    }
}
