using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Speicherlupe.Core;

/// <summary>Entscheidet als letzte Instanz, was nie gelöscht werden darf.</summary>
public static class Protector
{
    private static readonly string[] SystemAllowed =
        [@"Windows\Temp\*", @"Windows\Minidump\*", @"Windows\LiveKernelReports\*", @"Windows\MEMORY.DMP",
         @"Program Files (x86)\Steam\steamapps\shadercache\*", @"Program Files\Steam\steamapps\shadercache\*"];

    private static readonly HashSet<string> ProfileFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        "AppData", "Desktop", "Documents", "Downloads", "Pictures", "Videos", "Music", "Favorites", "Contacts",
        "Links", "Saved Games", "Searches", "OneDrive", ".ssh", ".gnupg",
    };

    private static readonly HashSet<string> RootBlocked = new(StringComparer.OrdinalIgnoreCase)
    {
        "Windows", "Program Files", "Program Files (x86)", "Recovery", "Boot", "EFI", "System Volume Information",
        "$Recycle.Bin", "$WinREAgent", "Windows.old", "$WINDOWS.~BT", "$Windows.~WS", "MSOCache",
        "pagefile.sys", "swapfile.sys", "hiberfil.sys", "bootmgr", "BOOTNXT", "DumpStack.log.tmp",
    };

    /// <summary>Der Grund, warum etwas gesperrt ist, oder <c>null</c>, wenn es gelöscht werden darf.</summary>
    public static string? WhyNot(string path)
    {
        var parts = path.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries).ToList();
        if (path.StartsWith(@"\\", StringComparison.Ordinal) || parts.Count == 0 || parts[0].Length != 2 || parts[0][1] != ':')
            return "Der Ort liegt nicht auf einem eigenen Laufwerk.";
        if (parts.Any(p => p is "." or ".." || p.Contains(':') && p != parts[0] || p.Contains('~') && !p.StartsWith('$') && System.Text.RegularExpressions.Regex.IsMatch(p, @"^[^.]{1,8}~\d+(\..{0,3})?$")))
            return "Der Pfad ist nicht eindeutig.";
        parts.RemoveAt(0);
        if (parts.Count == 0) return "Ein ganzes Laufwerk löscht die Speicherlupe nicht.";
        // Windows ignoriert Punkte und Leerzeichen am Ende eines Namens.
        if (parts.Any(p => p.EndsWith('.') || p.EndsWith(' '))) return "Der Pfad ist nicht eindeutig.";

        var first = parts[0];
        if (SystemAllowed.Any(a => Under(a, parts))) return null;
        if (RootBlocked.Contains(first))
            return first.StartsWith("Program Files", StringComparison.OrdinalIgnoreCase)
                ? "Programme bitte über die Windows-Einstellungen deinstallieren."
                : "Das gehört zu Windows.";
        if (first.Equals("ProgramData", StringComparison.OrdinalIgnoreCase))
            return Under(@"ProgramData\NVIDIA Corporation\Downloader\*", parts)
                || Under(@"ProgramData\Microsoft\Windows\WER\ReportArchive\*", parts)
                || Under(@"ProgramData\Microsoft\Windows\WER\ReportQueue\*", parts)
                ? null : "Hier liegen Daten, die Programme brauchen.";
        if (first.Equals("Users", StringComparison.OrdinalIgnoreCase))
        {
            if (parts.Count <= 2) return "Ein ganzes Benutzerkonto löscht die Speicherlupe nicht.";
            if (parts.Count == 3 && (ProfileFolders.Contains(parts[2]) || parts[2].StartsWith("OneDrive", StringComparison.OrdinalIgnoreCase)
                || parts[2].StartsWith("NTUSER", StringComparison.OrdinalIgnoreCase)))
                return "Diesen Ordner braucht dein Benutzerkonto.";
            if (parts[2].Equals("AppData", StringComparison.OrdinalIgnoreCase))
            {
                if (parts.Count <= 4) return "Hier liegen die Daten deiner Apps.";
                if (parts[4].Equals("Microsoft", StringComparison.OrdinalIgnoreCase) && parts.Count == 5) return "Hier liegen Daten von Windows.";
            }
            if (parts[2].Equals(".ssh", StringComparison.OrdinalIgnoreCase) || parts[2].Equals(".gnupg", StringComparison.OrdinalIgnoreCase))
                return "Hier liegen Schlüssel, die sich nicht wiederherstellen lassen.";
        }
        return null;
    }

    private static bool Under(string pattern, List<string> parts)
    {
        var want = pattern.Split('\\');
        var open = want[^1] == "*";
        var length = open ? want.Length - 1 : want.Length;
        if (open ? parts.Count <= length : parts.Count != length) return false;
        for (var i = 0; i < length; i++) if (!want[i].Equals(parts[i], StringComparison.OrdinalIgnoreCase)) return false;
        return true;
    }

    /// <summary>Führt ein Verweis im Pfad woandershin, gilt die Prüfung nicht mehr.</summary>
    public static bool GoesThroughLink(string path)
    {
        for (var at = Path.GetDirectoryName(path); !string.IsNullOrEmpty(at) && at != Path.GetPathRoot(at); at = Path.GetDirectoryName(at))
            if (new DirectoryInfo(at) is { Exists: true, LinkTarget: not null }) return true;
        return false;
    }
}

public sealed record CleanResult(int Removed, long Bytes, int Skipped, string? Problem, bool Cancelled = false)
{
    public static CleanResult operator +(CleanResult a, CleanResult b) =>
        new(a.Removed + b.Removed, a.Bytes + b.Bytes, a.Skipped + b.Skipped, a.Problem ?? b.Problem, a.Cancelled || b.Cancelled);
}

/// <summary>Löscht Ausgewähltes. Folgt nie einem Verweis und prüft jeden Ort noch einmal.</summary>
public sealed class Cleaner(Func<string, string?>? whyNot = null)
{
    private readonly Func<string, string?> _whyNot = whyNot ?? Protector.WhyNot;

    /// <summary>
    /// Was zu einem Fund wirklich gelöscht wird. Bei bekannten Ordnern ist das der Inhalt,
    /// der Ordner selbst bleibt stehen, weil manche Apps ihn erwarten.
    /// </summary>
    public List<string> Expand(Target target, Rule? rule, DateTime now)
    {
        if (target.File is not null || rule is null || rule.NeedsSibling is not null || rule == Analyzer.OldDownloads || rule == Analyzer.ForgottenFiles)
            return [target.Path];
        var result = new List<string>();
        try
        {
            foreach (var entry in new DirectoryInfo(target.Path).EnumerateFileSystemInfos())
                if (rule.KeepNewerThan == TimeSpan.Zero || Newest(entry) < now - rule.KeepNewerThan) result.Add(entry.FullName);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return result;
    }

    private static DateTime Newest(FileSystemInfo entry)
    {
        var newest = entry.LastWriteTimeUtc > entry.CreationTimeUtc ? entry.LastWriteTimeUtc : entry.CreationTimeUtc;
        if (entry is not DirectoryInfo folder || entry.LinkTarget is not null) return newest;
        try
        {
            foreach (var child in folder.EnumerateFileSystemInfos())
            {
                var date = Newest(child);
                if (date > newest) newest = date;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return DateTime.MaxValue; }
        return newest;
    }

    public string? Blocked(string path) =>
        _whyNot(path) ?? (Protector.GoesThroughLink(path) ? "Der Ordner verweist an einen anderen Ort." : null);

    /// <summary>Löscht endgültig. Was gerade benutzt wird, bleibt liegen.</summary>
    public CleanResult DeleteForever(IEnumerable<string> paths, CancellationToken cancel = default)
    {
        var result = new CleanResult(0, 0, 0, null);
        foreach (var path in paths)
        {
            cancel.ThrowIfCancellationRequested();
            if (Blocked(path) is { } reason) { result += new CleanResult(0, 0, 1, reason); continue; }
            result += Remove(path);
        }
        return result;
    }

    private static CleanResult Remove(string path)
    {
        try
        {
            var attributes = File.GetAttributes(path);
            var isFolder = attributes.HasFlag(FileAttributes.Directory);
            FileSystemInfo info = isFolder ? new DirectoryInfo(path) : new FileInfo(path);
            if (info.LinkTarget is not null)
            {
                info.Delete(); // Nur den Verweis, nicht das Ziel.
                return new(1, 0, 0, null);
            }
            if (info is FileInfo file)
            {
                var size = file.Length;
                if (file.IsReadOnly) file.IsReadOnly = false;
                file.Delete();
                return new(1, size, 0, null);
            }
            var result = new CleanResult(0, 0, 0, null);
            foreach (var child in Directory.EnumerateFileSystemEntries(path, "*", new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false }).ToList())
                result += Remove(child);
            if (result.Skipped == 0)
            {
                if (attributes.HasFlag(FileAttributes.ReadOnly)) File.SetAttributes(path, attributes & ~FileAttributes.ReadOnly);
                Directory.Delete(path, false);
            }
            return result;
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return new(0, 0, 0, null); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new(0, 0, 1, null); }
    }

    /// <summary>Verschiebt in den Papierkorb. Passt etwas nicht hinein, fragt Windows nach.</summary>
    [SupportedOSPlatform("windows")]
    public CleanResult MoveToBin(IEnumerable<string> paths, nint window)
    {
        var result = new CleanResult(0, 0, 0, null);
        var allowed = new List<string>();
        foreach (var path in paths)
        {
            if (Blocked(path) is { } reason) result += new CleanResult(0, 0, 1, reason);
            else if (path.Length >= 260) result += new CleanResult(0, 0, 1, "Der Pfad ist zu lang für den Papierkorb.");
            else allowed.Add(path);
        }
        foreach (var part in allowed.Chunk(200))
        {
            var before = part.ToDictionary(p => p, SizeOf);
            var code = Recycle(part, window);
            // Eine benutzte Datei hält sonst alles auf, was nach ihr kommt.
            if (code != 0 && !WasCancelled(code) && part.Length > 1)
                foreach (var path in part.Where(Path.Exists))
                    if (WasCancelled(code = Recycle([path], window))) break;
            foreach (var (path, size) in before)
                result += Path.Exists(path) ? new CleanResult(0, 0, 1, null) : new CleanResult(1, size, 0, null);
            if (WasCancelled(code)) return result with { Cancelled = true };
        }
        return result;
    }

    private static bool WasCancelled(int code) => code is 1223 or 0x75;

    private static int Recycle(IReadOnlyCollection<string> paths, nint window)
    {
        var operation = new ShellOperation
        {
            Window = window,
            Function = 3, // Löschen
            From = string.Join('\0', paths) + "\0\0",
            // Papierkorb, ohne Rückfrage, aber mit Warnung vor endgültigem Löschen.
            Flags = 0x0040 | 0x0010 | 0x4000 | 0x0400,
        };
        return SHFileOperationW(ref operation);
    }

    private static long SizeOf(string path)
    {
        try
        {
            return File.Exists(path) ? new FileInfo(path).Length : new DirectoryInfo(path)
                .EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = true })
                .Sum(f => f.Length);
        }
        catch (IOException) { return 0; }
    }

    [SupportedOSPlatform("windows")]
    public static bool EmptyBin(nint window, string drive) => SHEmptyRecycleBinW(window, drive, 1) is 0 or unchecked((int)0x8000FFFF);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShellOperation
    {
        public nint Window;
        public uint Function;
        public string From;
        public string? To;
        public ushort Flags;
        [MarshalAs(UnmanagedType.Bool)] public bool Aborted;
        public nint Mappings;
        public string? Title;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int SHFileOperationW(ref ShellOperation operation);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int SHEmptyRecycleBinW(nint window, string root, uint flags);
}
