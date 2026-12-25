namespace Speicherlupe.Core;

/// <summary>Eine erfundene Festplatte für Bilder, Vorführung und Tests. Sie liest nie echte Dateien.</summary>
public sealed class DemoDisk : IDirectoryReader
{
    private const long MB = 1024 * 1024;
    private readonly Dictionary<string, Dictionary<string, RawEntry>> _folders = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _denied = new(StringComparer.OrdinalIgnoreCase);
    private readonly DateTime _now;

    public DemoDisk(DateTime now) { _now = now; _folders[""] = new(StringComparer.OrdinalIgnoreCase); }

    public DemoDisk File(string path, double megabytes, int days = 20, long id = 0)
    {
        var size = (long)(megabytes * MB);
        var at = path.LastIndexOf('\\');
        var folder = at < 0 ? "" : path[..at];
        Folder(folder);
        _folders[folder][path[(at + 1)..]] = new(path[(at + 1)..], false, false, false, size, size, _now.AddDays(-days), id);
        return this;
    }

    public DemoDisk Folder(string path)
    {
        if (_folders.ContainsKey(path)) return this;
        _folders[path] = new(StringComparer.OrdinalIgnoreCase);
        var at = path.LastIndexOf('\\');
        var parent = at < 0 ? "" : path[..at];
        Folder(parent);
        _folders[parent][path[(at + 1)..]] = new(path[(at + 1)..], true, false, false, 0, 0, _now, 0);
        return this;
    }

    public DemoDisk Deny(string path) { Folder(path); _denied.Add(path); return this; }

    public bool Exists(string path)
    {
        var key = Key(path);
        var at = key.LastIndexOf('\\');
        return _folders.TryGetValue(at < 0 ? "" : key[..at], out var entries) && entries.ContainsKey(key[(at + 1)..]);
    }

    public void Read(string path, List<RawEntry> into)
    {
        var key = Key(path);
        if (_denied.Contains(key)) throw new UnauthorizedAccessException(path);
        if (_folders.TryGetValue(key, out var entries)) into.AddRange(entries.Values);
    }

    private static string Key(string path)
    {
        var at = path.IndexOf("C:", StringComparison.Ordinal);
        return (at < 0 ? path : path[(at + 2)..]).Replace('/', '\\').Trim('\\');
    }

    public DiskReport Report(long total = 510L * 1024 * MB, long free = 26L * 1024 * MB)
    {
        var root = new Scanner(this).Scan(@"C:\");
        return Analyzer.Analyze(root, new VolumeInfo(@"C:\", "Windows", total, free), _now, Exists);
    }

    public static DemoDisk Create(DateTime now)
    {
        const string me = @"Users\Alex\";
        const string local = me + @"AppData\Local\", roaming = me + @"AppData\Roaming\";
        var disk = new DemoDisk(now)
            .File(@"Windows\System32\ntoskrnl.exe", 12).File(@"Windows\System32\bibliotheken.dll", 6200).File(@"Windows\System32\DriverStore\FileRepository\nv_disp.inf\nvlddmkm.sys", 3900)
            .File(@"Windows\WinSxS\komponenten.bin", 5400).File(@"Windows\Installer\1a2b3c.msi", 2700).File(@"Windows\SoftwareDistribution\Download\paket.cab", 3300)
            .File(@"Windows\Fonts\schriften.ttc", 380).File(@"Windows\assembly\native.dll", 1500).File(@"Windows\Temp\setup.tmp", 640).File(@"Windows\MEMORY.DMP", 1400, 60)
            .File("pagefile.sys", 9700, 0).File("swapfile.sys", 16, 0).File("hiberfil.sys", 6500, 0)
            .Deny("System Volume Information")
            .File(@"$Recycle.Bin\S-1-5-21\$R1.mp4", 7300, 30).File(@"$Recycle.Bin\S-1-5-21\$R2.zip", 2100, 80)
            .File(@"Windows.old\Windows\System32\alt.dll", 14800, 25)
            .File(@"Program Files\Adobe\Adobe Premiere Pro 2026\premiere.dll", 7900).File(@"Program Files\Microsoft Office\root\office.dll", 3600)
            .File(@"Program Files\Blender Foundation\blender.exe", 1200).File(@"Program Files\Google\Chrome\chrome.dll", 720).File(@"Program Files (x86)\Microsoft\Edge\msedge.dll", 860)
            .File(@"Program Files\WindowsApps\Microsoft.Photos_2026.1_x64__8wekyb3d8bbwe\fotos.dll", 410)
            .File(@"Program Files (x86)\Steam\steamapps\common\Baldurs Gate 3\Data\Textures_1.pak", 88000, 200).File(@"Program Files (x86)\Steam\steamapps\common\Baldurs Gate 3\Data\Voice.pak", 41000, 200)
            .File(@"Program Files (x86)\Steam\steamapps\common\Cyberpunk 2077\archive\basegame.archive", 64000, 120).File(@"Program Files (x86)\Steam\steamapps\common\Hades II\Content\game.pak", 9800, 40)
            .File(@"Program Files (x86)\Steam\steamapps\shadercache\1086940\fozpipelines.foz", 3400).File(@"Program Files (x86)\Steam\steam.dll", 900)
            .File(@"Program Files\Epic Games\Fortnite\FortniteGame\pakchunk.ucas", 31000, 70)
            .File(local + @"Temp\installer\daten.cab", 4700, 40).File(local + @"Temp\frisch.tmp", 35, 0)
            .File(local + @"Google\Chrome\User Data\Default\Cache\Cache_Data\data_3", 1900).File(local + @"Google\Chrome\User Data\Default\Code Cache\js\index", 420).File(local + @"Google\Chrome\User Data\Default\History", 160)
            .File(local + @"Microsoft\Edge\User Data\Default\Cache\Cache_Data\data_3", 610).File(local + @"NVIDIA\DXCache\shader.nvph", 2300)
            .File(local + @"Spotify\Storage\lieder.file", 5200).File(local + @"CrashDumps\spiel.exe.dmp", 870, 90).File(local + @"Programs\Microsoft VS Code\Code.exe", 390)
            .File(local + @"Packages\5319275A.WhatsAppDesktop_cv1g1gvanyjgm\LocalState\medien.db", 6100).File(local + @"Beispiel-App\Cache\blob.bin", 730)
            .File(local + @"Docker\wsl\disk\docker_data.vhdx", 23500, 15)
            .File(roaming + @"discord\Cache\Cache_Data\data_2", 1300).File(roaming + @"Notion\notion.db", 820).File(roaming + @"Adobe\Common\Media Cache Files\clip.cfa", 5900, 50)
            .File(roaming + @"Apple Computer\MobileSync\Backup\00008110-001A\Manifest.db", 27400, 420)
            .File(me + @"Videos\Urlaub Norwegen\DJI_0042.mp4", 14200, 700).File(me + @"Videos\Urlaub Norwegen\DJI_0043.mp4", 9600, 700).File(me + @"Videos\Aufnahmen\Gameplay 2026-08.mkv", 11800, 130)
            .File(me + @"Pictures\2025\IMG_1001.CR3", 5200, 420).File(me + @"Pictures\2026\IMG_4410.CR3", 7100, 90).File(me + @"Music\Sammlung\album.flac", 4300, 600)
            .File(me + @"Downloads\ubuntu-24.04-desktop-amd64.iso", 6100, 240).File(me + @"Downloads\treiber-paket.exe", 1100, 190).File(me + @"Downloads\Projektunterlagen.zip", 2400, 6)
            .File(me + @"Documents\Archiv\postfach-2023.pst", 3900, 900).File(me + @"Documents\Studium\skripte.pdf", 740, 100)
            .File(me + @"Projekte\webshop\node_modules\pakete.js", 1250, 300).File(me + @"Projekte\webshop\package.json", 0.01, 300).File(me + @"Projekte\webshop\src\app.ts", 4, 300)
            .File(me + @".ollama\models\blobs\sha256-7c23", 8200, 60).File(me + @".ollama\models\blobs\sha256-91ab", 4700, 200)
            .File(@"ProgramData\Package Cache\vc_redist.cab", 560).File(@"ProgramData\Beispiel\daten.bin", 430);
        return disk;
    }
}
