using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace Speicherlupe.Core;

public readonly record struct RawEntry(
    string Name, bool IsFolder, bool IsLink, bool IsCloudOnly, long Length, long Allocated, DateTime Modified, long FileId);

public interface IDirectoryReader
{
    /// <summary>Liest einen Ordner. Wirft <see cref="UnauthorizedAccessException"/> oder <see cref="IOException"/>.</summary>
    void Read(string path, List<RawEntry> into);
}

public static class DirectoryReaders
{
    public static IDirectoryReader ForThisSystem() =>
        OperatingSystem.IsWindows() ? new WindowsDirectoryReader() : new ManagedDirectoryReader();
}

/// <summary>Einfacher Weg für alle Systeme und für Netzlaufwerke. Kennt nur die Dateigröße.</summary>
public sealed class ManagedDirectoryReader : IDirectoryReader
{
    private static readonly EnumerationOptions All = new()
    {
        AttributesToSkip = 0, IgnoreInaccessible = false, RecurseSubdirectories = false,
    };

    public void Read(string path, List<RawEntry> into)
    {
        foreach (var info in new DirectoryInfo(path).EnumerateFileSystemInfos("*", All))
        {
            var link = info.LinkTarget is not null;
            if (info is FileInfo file && !link)
                into.Add(new(file.Name, false, false, false, file.Length, file.Length, file.LastWriteTimeUtc, 0));
            else
                into.Add(new(info.Name, info is DirectoryInfo, link, false, 0, 0, info.LastWriteTimeUtc, 0));
        }
    }
}

/// <summary>
/// Liest einen ganzen Ordner mit einem Aufruf: Größe, tatsächlich belegter Platz und die
/// Dateinummer, an der man mehrfach verlinkte Dateien erkennt.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed unsafe class WindowsDirectoryReader : IDirectoryReader
{
    private const uint ListDirectory = 0x0001, Synchronize = 0x00100000, ShareAll = 7, OpenExisting = 3;
    private const uint BackupSemantics = 0x02000000, OpenReparsePoint = 0x00200000;
    private const int FileIdBothDirectoryInfo = 10, FileIdBothDirectoryRestartInfo = 11;
    private const int ErrorFileNotFound = 2, ErrorAccessDenied = 5, ErrorNoMoreFiles = 18, ErrorNotSupported = 50, ErrorInvalidParameter = 87, ErrorInvalidFunction = 1;
    private const uint AttrDirectory = 0x10, AttrReparse = 0x400, AttrOffline = 0x1000, AttrRecallOnOpen = 0x40000, AttrRecallOnAccess = 0x400000;
    /// <summary>Dieses Bit tragen alle Verweise, die für einen anderen Ort stehen.</summary>
    private const uint TagStandsForOther = 0x20000000;
    private const int BufferSize = 64 * 1024;

    private readonly ManagedDirectoryReader _fallback = new();

    public void Read(string path, List<RawEntry> into)
    {
        // Den Ordner selbst öffnen, ohne Filter wie die für Container oder Cloud-Dateien zu wecken.
        using var handle = CreateFileW(Extended(path), ListDirectory | Synchronize, ShareAll, 0, OpenExisting, BackupSemantics | OpenReparsePoint, 0);
        if (handle.IsInvalid) throw Problem(Marshal.GetLastPInvokeError(), path);

        var buffer = (byte*)NativeMemory.AlignedAlloc(BufferSize, 16);
        try
        {
            var infoClass = FileIdBothDirectoryRestartInfo;
            while (true)
            {
                if (!GetFileInformationByHandleEx(handle, infoClass, buffer, BufferSize))
                {
                    var error = Marshal.GetLastPInvokeError();
                    if (error is ErrorNoMoreFiles or ErrorFileNotFound) return;
                    if (infoClass == FileIdBothDirectoryRestartInfo && (error is ErrorNotSupported or ErrorInvalidParameter or ErrorInvalidFunction))
                    {
                        into.Clear();
                        _fallback.Read(path, into);
                        return;
                    }
                    throw Problem(error, path);
                }
                infoClass = FileIdBothDirectoryInfo;
                Parse(buffer, path, into);
            }
        }
        finally
        {
            NativeMemory.AlignedFree(buffer);
        }
    }

    private static void Parse(byte* entry, string folder, List<RawEntry> into)
    {
        while (true)
        {
            // FILE_ID_BOTH_DIR_INFO
            var next = *(uint*)entry;
            var modified = *(long*)(entry + 24);
            var length = *(long*)(entry + 40);
            var allocated = *(long*)(entry + 48);
            var attributes = *(uint*)(entry + 56);
            var nameBytes = *(int*)(entry + 60);
            var tag = *(uint*)(entry + 64); // Bei Analysepunkten steht hier deren Art.
            var id = *(long*)(entry + 96);
            if (id == -1) id = 0; // Das Dateisystem hat keine passende Nummer.
            var name = new ReadOnlySpan<char>(entry + 104, nameBytes / 2);

            if (name is not ("." or ".."))
            {
                var isFolder = (attributes & AttrDirectory) != 0;
                var special = (attributes & AttrReparse) != 0;
                var isLink = special && (tag & TagStandsForOther) != 0;
                var cloud = (attributes & (AttrRecallOnAccess | AttrRecallOnOpen | AttrOffline)) != 0;
                var text = name.ToString();
                // Von Windows gepackte Systemdateien melden hier 0. Dann einzeln nachfragen.
                // Nicht bei Analysepunkten, etwa in Containern: Ihr Inhalt liegt woanders, und das Öffnen kann hängen.
                if (!isFolder && !special && !cloud && allocated == 0 && length > 4096)
                    allocated = CompressedSize(Path.Join(folder, text)) ?? length;
                into.Add(new(text, isFolder, isLink || (isFolder && (attributes & AttrRecallOnOpen) != 0), cloud, length, allocated, Time(modified), id));
            }
            if (next == 0) return;
            entry += next;
        }
    }

    private static DateTime Time(long fileTime)
    {
        try { return DateTime.FromFileTimeUtc(fileTime); }
        catch (ArgumentOutOfRangeException) { return DateTime.UnixEpoch; }
    }

    private static long? CompressedSize(string path)
    {
        Marshal.SetLastPInvokeError(0);
        var low = GetCompressedFileSizeW(Extended(path), out var high);
        if (low == uint.MaxValue && Marshal.GetLastPInvokeError() != 0) return null;
        return ((long)high << 32) | low;
    }

    /// <summary>Pfadform ohne die alte Grenze von 260 Zeichen.</summary>
    internal static string Extended(string path) =>
        path.StartsWith(@"\\?\", StringComparison.Ordinal) ? path
        : path.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\?\UNC\" + path[2..]
        : @"\\?\" + path;

    private static Exception Problem(int error, string path) => error == ErrorAccessDenied
        ? new UnauthorizedAccessException(path)
        : new IOException($"{new Win32Exception(error).Message} ({path})");

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, nint security, uint creation, uint flags, nint template);

    [DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandleEx(SafeFileHandle handle, int infoClass, void* buffer, uint size);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    private static extern uint GetCompressedFileSizeW(string name, out uint high);
}
