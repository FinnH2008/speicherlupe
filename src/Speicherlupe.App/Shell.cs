using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;

namespace Speicherlupe.App;

public static class Shell
{
    public static void Show(string path)
    {
        // Der Explorer versteht keine Argumentliste, deshalb die Anführungszeichen von Hand. In Pfaden kommen sie nicht vor.
        if (Path.Exists(path)) Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), $"/select,\"{path}\""));
        else MessageBox.Show("Diesen Ort gibt es nicht mehr.", "Speicherlupe");
    }

    public static void OpenTool(string tool)
    {
        var target = tool.EndsWith(".exe", StringComparison.Ordinal) ? Path.Combine(Environment.SystemDirectory, tool) : tool;
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
        catch (Win32Exception) { MessageBox.Show("Das ließ sich nicht öffnen.", "Speicherlupe"); }
    }
}
