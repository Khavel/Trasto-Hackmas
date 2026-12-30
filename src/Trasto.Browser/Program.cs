using System.Runtime.InteropServices.JavaScript;
using Trasto.Workbench;

[assembly: System.Runtime.Versioning.SupportedOSPlatform("browser")]

return;

public static partial class TrastoLab
{
    static readonly Session Current = new();

    [JSExport]
    public static string SamplePair(int variant) => PairInspector.Example(variant);

    [JSExport]
    public static string TryShift(int failed) => PairInspector.TryShift(failed);

    // Marshalled arrays are transient managed copies. No input survives as
    // session state, and the caller also releases its own two buffers.
    [JSExport]
    public static string Compare(byte[] before, byte[] after)
    {
        try { return PairInspector.Compare(before,after); }
        finally
        {
            if (before != null) Array.Clear(before);
            if (after != null) Array.Clear(after);
        }
    }

    [JSExport]
    public static Task<string> Try(string choice) => Current.RunAsync(choice);
}
