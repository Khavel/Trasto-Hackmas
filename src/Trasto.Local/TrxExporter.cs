using System.Globalization;
using Trasto.Decisions;

namespace Trasto.Local;

internal static class TrxExporter
{
    // The source is an explicit choice, never a search for reports in a workspace.
    internal static FileStream OpenLocal(string path, bool replaceable=false)
    {
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\",StringComparison.Ordinal) ||
            path.StartsWith("//",StringComparison.Ordinal) || !path.EndsWith(".trx",StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException();
        var file = new FileInfo(path);
        if (OperatingSystem.IsWindows())
        {
            // Exclude mapped network drives, alternate streams and device paths.
            var root=Path.GetPathRoot(file.FullName);
            if (root is not {Length:3} || file.FullName.AsSpan(3).Contains(':') ||
                new DriveInfo(root).DriveType is not (DriveType.Fixed or DriveType.Removable))
                throw new InvalidDataException();
        }
        if (file.FullName.StartsWith(@"\\",StringComparison.Ordinal) || file.LinkTarget != null)
            throw new InvalidDataException();
        for (var dir = file.Directory; dir != null; dir = dir.Parent)
        {
            if (dir.LinkTarget != null || (dir.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException();
            // The system temp path on some Unix hosts goes through an OS-provided alias.
            if (!OperatingSystem.IsWindows()) break;
        }
        var attrs = File.GetAttributes(file.FullName);
        if ((attrs & (FileAttributes.Directory | FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0)
            throw new InvalidDataException();
        var input = new FileStream(file.FullName, FileMode.Open, FileAccess.Read,
            replaceable ? FileShare.Read | FileShare.Delete : FileShare.Read);
        try
        {
            if (input.Length > 16 * 1024 * 1024) throw new InvalidDataException();
            return input;
        }
        catch { input.Dispose(); throw; }
    }

    // Deliberately support only flat, finished runs. Never infer failures from skipped tests.
    internal static NightReport Read(Stream stream, int runNumber, DateTimeOffset now)
    {
        if (runNumber <= 0) throw new InvalidDataException();
        var result = ReadLocal(stream, now);
        return new(runNumber, result.Total, result.Passed,
            result.Finished.UtcDateTime.ToString(NightReport.UtcFormat, CultureInfo.InvariantCulture));
    }

    internal static LocalRun ReadLocal(Stream stream, DateTimeOffset now)
    {
        var run = TrxReader.Read(stream, now);
        return new(run.Finished, run.Total, run.Passed);
    }
}
