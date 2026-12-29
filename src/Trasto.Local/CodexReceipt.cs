using System.Text.Json;

namespace Trasto.Local;

internal enum ReadFlag { Unavailable, Unread, Read }
internal enum Disposition { Keep, Retry, Dismiss }

// A thread/read receipt is a sibling of the thread, never a property of the thread.
// Only carry a cleaned label, the tri-state flag and the freshness bound back to the UI.
internal sealed record CodexReceipt(Guid Id, SessionLabel Label, ReadFlag Flag, long Updated)
{
    internal static CodexReceipt Parse(JsonElement result, Guid requested)
    {
        if (requested==Guid.Empty || result.ValueKind!=JsonValueKind.Object ||
            !result.TryGetProperty("thread",out var thread) || thread.ValueKind!=JsonValueKind.Object)
            throw new InvalidDataException("Missing thread metadata");
        var label=SessionLabel.Parse(thread,requested);
        if (thread.TryGetProperty("turns",out var turns) &&
            (turns.ValueKind!=JsonValueKind.Array || turns.GetArrayLength()!=0))
            throw new InvalidDataException("Unexpected transcript");
        long updated=thread.TryGetProperty("updatedAt",out var time) && time.ValueKind==JsonValueKind.Number &&
            time.TryGetInt64(out long value) ? value : 0L;
        var unknown=new CodexReceipt(requested,label,ReadFlag.Unavailable,updated);
        if (thread.TryGetProperty("ephemeral",out var e) && e.ValueKind!=JsonValueKind.False) return unknown;
        if (!result.TryGetProperty("readState",out var state) || state.ValueKind!=JsonValueKind.Object ||
            !state.TryGetProperty("revision",out var revision) || revision.ValueKind!=JsonValueKind.String ||
            string.IsNullOrWhiteSpace(revision.GetString()) || !state.TryGetProperty("firstUnread",out var unread))
            return unknown;
        if (unread.ValueKind==JsonValueKind.Null) return unknown with { Flag=ReadFlag.Read };
        if (unread.ValueKind==JsonValueKind.Object && unread.TryGetProperty("type",out var type) &&
            type.ValueKind==JsonValueKind.String && type.GetString() is "turn" or "threadStart")
            return unknown with { Flag=ReadFlag.Unread };
        return unknown;
    }

    // Stop can precede the durable receipt. A reply received before the grace period
    // must never become authoritative merely because it sat in a queue.
    internal static readonly TimeSpan Grace=TimeSpan.FromSeconds(5);
    internal Disposition Decide(AgentSignal requested,AgentSignal? current,DateTimeOffset sentAt)
    {
        if (requested.Agent!=Agent.Codex || requested.Session!=Id || Id==Guid.Empty ||
            requested.State!=Activity.Finished || current?.Agent!=Agent.Codex || current.Session!=Id ||
            current.At!=requested.At || current.State!=Activity.Finished ||
            requested.At>sentAt || sentAt-requested.At>TimeSpan.FromDays(1) ||
            Flag==ReadFlag.Unread) return Disposition.Keep;
        if (sentAt-requested.At<Grace) return Disposition.Retry;
        // Never interpret absent, stale or implausible metadata as an acknowledgement.
        if (Flag!=ReadFlag.Read || Updated<requested.At.ToUnixTimeSeconds() ||
            Updated>sentAt.ToUnixTimeSeconds()+5) return Disposition.Keep;
        return Disposition.Dismiss;
    }
}
