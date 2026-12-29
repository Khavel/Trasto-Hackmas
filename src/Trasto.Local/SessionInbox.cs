using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Trasto.Local;

internal static class SessionInbox
{
    internal const int Limit = 32;
    internal static bool IsSignal(string? name) => name is "Claude.json" or "Codex.json" ||
        name != null && Regex.IsMatch(name, @"\A(Claude|Codex)-[0-9a-f]{32}\.json\z");

    internal static string? Clean(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;
        var text = new StringBuilder();
        bool gap = false;
        foreach (Rune r in input.EnumerateRunes())
        {
            if (Rune.IsWhiteSpace(r) || Rune.GetUnicodeCategory(r) is UnicodeCategory.Control or UnicodeCategory.Format)
            { gap = text.Length > 0; continue; }
            if (text.Length + r.Utf16SequenceLength + (gap ? 1 : 0) > 96) break;
            if (gap) text.Append(' ');
            text.Append(r.ToString());
            gap = false;
        }
        return text.Length == 0 ? null : text.ToString();
    }

    internal static bool Valid(string? label) => Clean(label) == label;
    internal static string? Folder(string? cwd)
    {
        var leaf = cwd?.TrimEnd('/', '\\').Split('/', '\\').LastOrDefault();
        return leaf is null or "." or ".." || leaf.Contains(':') ? null : Clean(leaf);
    }

    internal static AgentSignal? FromHook(ReadOnlyMemory<byte> data, Agent source,
        Guid? only, DateTimeOffset now, string directory)
    {
        using var doc = JsonDocument.Parse(data, new JsonDocumentOptions { MaxDepth = 48, AllowDuplicateProperties = false });
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object) return null;
        string? Field(string key) => root.TryGetProperty(key, out var item) && item.ValueKind == JsonValueKind.String
            ? item.GetString() : null;
        if (!Guid.TryParseExact(Field("session_id"), "D", out var id) || id == Guid.Empty ||
            (only.HasValue && id != only) || Field("agent_id") != null) return null;
        var state = AgentSignal.Parse(source, true, data);
        if (state == null) return null;
        var signal = new AgentSignal(source, state.Value, now, id, null, Folder(Field("cwd")));
        if (source == Agent.Claude)
        {
            var title = Clean(Field("session_title"));
            if (title == null && state != Activity.Started)
                title = AgentSignal.ReadFile(Path.Combine(directory, signal.FileName), now)?.Title;
            signal = signal with { Title = title };
        }
        return signal;
    }

    internal static int Relay(Stream stream, Agent source, string directory, Guid? only, bool digest = false)
    {
        try
        {
            byte[] data = new byte[1024 * 1024 + 1];
            int n = stream.ReadAtLeast(data, data.Length, false);
            if (n > 0 && n < data.Length)
            {
                var now = DateTimeOffset.UtcNow;
                var signal = FromHook(data.AsMemory(0, n), source, only, now, directory);
                if (signal != null)
                {
                    if (digest && Directory.GetParent(directory) is { } root)
                    {
                        signal = signal with { Group=null, Title=null };
                        if (!File.Exists(Path.Combine(root.FullName,"discreto.local")))
                        {
                            Hint hint=Hint.None;
                            if (signal.State==Activity.Finished)
                            {
                                using var doc=JsonDocument.Parse(data.AsMemory(0,n));
                                if (doc.RootElement.TryGetProperty("last_assistant_message",out var field) &&
                                    field.ValueKind==JsonValueKind.String) hint=Note.Classify(field.GetString());
                            }
                            NoteStore.Record(Path.Combine(root.FullName,"Historial"),Note.From(signal,hint));
                        }
                    }
                    signal.Save(directory);
                    Recent(directory, now, prune: true);
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException
            or JsonException or InvalidOperationException or ArgumentException) { }
        Console.WriteLine("{}");
        return 0;
    }

    internal static AgentSignal[] Recent(string folder, DateTimeOffset now, bool prune = false)
    {
        try
        {
            var directory = new DirectoryInfo(folder);
            if (!directory.Exists || directory.LinkTarget != null) return [];
            var entries = directory.EnumerateFiles("*.json").Where(f => IsSignal(f.Name) && f.LinkTarget == null)
                .OrderByDescending(f => f.LastWriteTimeUtc).Take(256).ToArray();
            if (prune)
            {
                foreach (var old in entries.Where((file,i) => file.LastWriteTimeUtc < now.UtcDateTime.AddDays(-1)
                    || (i >= Limit && file.LastWriteTimeUtc < now.UtcDateTime.AddMinutes(-1))))
                {
                    try { if (File.GetLastWriteTimeUtc(old.FullName) == old.LastWriteTimeUtc) old.Delete(); }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                }
            }
            return entries.Select(f => AgentSignal.ReadFile(f.FullName, now)).OfType<AgentSignal>()
                .OrderByDescending(s => s.At).Take(Limit).ToArray();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }
}

internal sealed record SessionLabel(string? Title, string? Group)
{
    internal static SessionLabel Parse(JsonElement thread, Guid id)
    {
        string? Field(JsonElement element, string key) =>
            element.ValueKind == JsonValueKind.Object && element.TryGetProperty(key, out var value)
            && value.ValueKind == JsonValueKind.String ? SessionInbox.Clean(value.GetString()) : null;
        if (!Guid.TryParse(Field(thread, "id"), out var actual) || actual != id)
            throw new InvalidDataException();
        string? Named(string key) => thread.TryGetProperty(key, out var obj) ? Field(obj,"name") : null;
        var name = Field(thread, "name");
        if (name != null)
            name = SessionInbox.Clean(Regex.Replace(name, @"^(?:🔵 En curso|🟡 Revisar|🔴 Te toca|⏳ Espera) · ", ""));
        return new(name, Named("project") ?? Named("section") ?? SessionInbox.Folder(Field(thread,"cwd")));
    }

    internal static string? Link(AgentSignal signal) =>
        signal.Agent == Agent.Codex && signal.Session is Guid id && id != Guid.Empty ? $"codex://threads/{id:D}" : null;
}
