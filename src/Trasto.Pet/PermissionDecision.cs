using System.Runtime.InteropServices;
using Trasto.Local;
using Activity = Trasto.Local.Activity;

namespace Trasto.Pet;

// Diagnostic format observed on Windows. The handler emits a decision even if
// the approved process never starts. No permission action is performed here.
internal readonly record struct PermissionDecision(Guid Thread, DateTimeOffset Asked, Activity Result)
{
    internal bool Matches(AgentSignal? s) => Thread!=Guid.Empty &&
        Result is Activity.Approved or Activity.Declined &&
        s is {Agent:Agent.Codex,State:Activity.Waiting} && s.Session==Thread && s.At==Asked;

    // Several requests can overlap. Don't clear the last one on the first answer.
    internal static DateTimeOffset[] Requests(AgentSignal s,IEnumerable<Note> notes)
    {
        if(s is not {Agent:Agent.Codex,State:Activity.Waiting,Session:Guid id} || id==Guid.Empty)return [];
        var turn=notes.Where(n=>n.Agent==s.Agent && n.Session==id && n.At<=s.At)
            .OrderByDescending(n=>n.At).TakeWhile(n=>n.State==Activity.Waiting);
        return turn.Select(n=>n.At).Append(s.At).Distinct().Order().ToArray();
    }

    internal static PermissionDecision? Match(Guid id, DateTimeOffset[] asks,
        IReadOnlyList<(DateTimeOffset At,Activity Decision)> answers,DateTimeOffset now)
    {
        if(id==Guid.Empty || asks.Length is 0 or >8 || answers.Count!=asks.Length)return null;
        for(int i=0;i<asks.Length;i++)
            if(answers[i].At<=asks[i] || answers[i].At>now ||
               answers[i].Decision is not (Activity.Approved or Activity.Declined) ||
               (i>0 && (asks[i]<=asks[i-1] || answers[i].At<=answers[i-1].At)))return null;
        // The hooks provide no call ID. For simultaneous prompts a mixed result
        // can't be attributed to one of them. Preserve the warning in that case.
        if(answers.Select(a=>a.Decision).Distinct().Count()!=1 &&
            Enumerable.Range(1,asks.Length-1).Any(i=>answers[i-1].At>=asks[i]))return null;
        return new(id,asks[^1],answers[^1].Decision);
    }

    // The managed process receives only timestamps and a closed decision label.
    // Unknown formats, including unrelated mentions of approvals, never clear a request.
    const string Sql="""
        SELECT ts, ts_nanos,
            CASE WHEN feedback_log_body GLOB '*, decision: approved }' THEN 1
                 WHEN feedback_log_body GLOB '*, decision: denied }' THEN 2 ELSE 0 END
        FROM logs
        WHERE thread_id=?1 AND ts>=?2 AND ts<=?3
          AND (ts>?2 OR ts_nanos>?4)
          AND target='codex_core::session::handlers'
          AND feedback_log_body GLOB '*operation="exec_approval"*op=ExecApproval { id: "*", turn_id: Some("*"), decision: * }'
        ORDER BY ts, ts_nanos LIMIT 9
        """;

    internal static PermissionDecision? Read(string file, Guid id, DateTimeOffset[] asks,DateTimeOffset now)
    {
        if(id==Guid.Empty || asks.Length is 0 or >8 || asks[^1]>now || now-asks[0]>=TimeSpan.FromDays(1))return null;
        nint db=0, stmt=0;
        try
        {
            var info=new FileInfo(file);
            if(!info.Exists || info.LinkTarget!=null || info.Directory?.LinkTarget!=null)return null;
            const int readOnly=1;
            if(sqlite3_open_v2(file,out db,readOnly,0)!=0 ||
                sqlite3_prepare_v2(db,Sql,-1,out stmt,0)!=0 ||
                sqlite3_bind_text(stmt,1,id.ToString("D"),-1,-1)!=0 ||
                sqlite3_bind_int64(stmt,2,asks[0].ToUnixTimeSeconds())!=0 ||
                sqlite3_bind_int64(stmt,3,now.ToUnixTimeSeconds())!=0 ||
                sqlite3_bind_int64(stmt,4,asks[0].UtcTicks%TimeSpan.TicksPerSecond*100)!=0)return null;
            List<(DateTimeOffset,Activity)> rows=[];
            int step;
            while((step=sqlite3_step(stmt))==100)
            {
                var nanos=sqlite3_column_int64(stmt,1);
                if(nanos is <0 or >=1_000_000_000)return null;
                var at=DateTimeOffset.FromUnixTimeSeconds(sqlite3_column_int64(stmt,0)).AddTicks(nanos/100);
                var value=sqlite3_column_int64(stmt,2);
                if(value is not (1 or 2))return null;
                rows.Add((at,value==1?Activity.Approved:Activity.Declined));
            }
            return step==101?Match(id,asks,rows,now):null;
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or ArgumentException or
            DllNotFoundException or EntryPointNotFoundException or BadImageFormatException or NotSupportedException)
        {return null;}
        finally
        {
            if(stmt!=0)sqlite3_finalize(stmt);
            if(db!=0)sqlite3_close(db);
        }
    }

    const string Lib="winsqlite3.dll";
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_open_v2([MarshalAs(UnmanagedType.LPUTF8Str)]string file,out nint db,int flags,nint vfs);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_prepare_v2(nint db,[MarshalAs(UnmanagedType.LPUTF8Str)]string sql,int size,out nint stmt,nint tail);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_bind_text(nint stmt,int n,[MarshalAs(UnmanagedType.LPUTF8Str)]string value,int length,nint destructor);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_bind_int64(nint stmt,int n,long value);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_step(nint stmt);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern long sqlite3_column_int64(nint stmt,int column);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_finalize(nint stmt);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_close(nint db);
}
