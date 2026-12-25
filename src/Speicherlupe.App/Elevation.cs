using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace Speicherlupe.App;

public static class Elevation
{
    public static bool IsAdmin { get; } = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

    /// <summary>Startet die App mit Administratorrechten neu. <c>false</c>, wenn der Mensch ablehnt.</summary>
    public static bool Restart(string? scanPath)
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true, Verb = "runas" };
        if (scanPath is not null) { start.ArgumentList.Add("--analysiere"); start.ArgumentList.Add(scanPath); }
        try { Process.Start(start); return true; }
        catch (Win32Exception) { return false; }
    }

    /// <summary>Mit dem Sicherungsrecht darf ein Administrator auch gesperrte Ordner lesen, aber nicht ändern.</summary>
    public static void AllowReadingEverything()
    {
        if (!OpenProcessToken(GetCurrentProcess(), 0x28, out var token)) return;
        try
        {
            var privileges = new Privileges { Count = 1, Attributes = 2 };
            if (LookupPrivilegeValueW(null, "SeBackupPrivilege", out privileges.Id))
                AdjustTokenPrivileges(token, false, ref privileges, 0, 0, 0);
        }
        finally { CloseHandle(token); }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct Privileges { public uint Count; public long Id; public uint Attributes; }

    [DllImport("kernel32.dll")] private static extern nint GetCurrentProcess();
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(nint handle);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool OpenProcessToken(nint process, uint access, out nint token);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool LookupPrivilegeValueW(string? system, string name, out long id);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool AdjustTokenPrivileges(nint token, bool disableAll, ref Privileges state, int length, nint previous, nint needed);
}
