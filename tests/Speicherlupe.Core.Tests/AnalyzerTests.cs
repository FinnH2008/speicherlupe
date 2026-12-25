using Speicherlupe.Core;

namespace Speicherlupe.Core.Tests;

public class AnalyzerTests
{
    private static readonly DateTime Now = new(2026, 12, 25, 12, 0, 0, DateTimeKind.Utc);
    private const long MB = 1024 * 1024;

    private static DiskReport Of(Action<DemoDisk> fill)
    {
        var disk = new DemoDisk(Now);
        fill(disk);
        return disk.Report();
    }

    private static DirNode Find(DirNode root, string path) =>
        path.Split('\\').Aggregate(root, (at, name) => at.Folders.Single(f => f.Name == name));

    [Fact]
    public void Jedes_Byte_landet_in_genau_einer_Kategorie()
    {
        var report = DemoDisk.Create(Now).Report();
        Assert.Equal(report.Volume!.Used, report.Total);
        foreach (var category in report.Categories.Where(c => c.Category != Category.Hidden))
            Assert.Equal(category.Size, category.Items.Sum(i => i.Size));
    }

    [Fact]
    public void Vorschlaege_zaehlen_nichts_doppelt()
    {
        var report = DemoDisk.Create(Now).Report();
        var paths = report.Findings.SelectMany(f => f.Targets).Select(t => t.Path).ToList();
        Assert.Equal(paths.Count, paths.Distinct().Count());
        foreach (var a in paths)
            Assert.DoesNotContain(paths, b => a != b && b.StartsWith(a + Path.DirectorySeparatorChar, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(@"Windows\System32\a.dll", Category.System)]
    [InlineData("pagefile.sys", Category.System)]
    [InlineData(@"Program Files (x86)\Steam\steamapps\common\Spiel\a.pak", Category.Games)]
    [InlineData(@"SteamLibrary\steamapps\common\Spiel\a.pak", Category.Games)]
    [InlineData(@"Games\Steam\steamapps\common\Spiel\a.pak", Category.Games)]
    [InlineData(@"Program Files\Werkzeug\film.mp4", Category.Programs)]
    [InlineData(@"Users\A\AppData\Local\Temp\a.tmp", Category.Cache)]
    [InlineData(@"Users\A\AppData\Local\Firma\Cache\a", Category.Cache)]
    [InlineData(@"Users\A\AppData\Roaming\Firma\a.db", Category.AppData)]
    [InlineData(@"Users\A\Videos\a.mp4", Category.Media)]
    [InlineData(@"Users\A\Documents\a.pdf", Category.Files)]
    [InlineData(@"Users\A\modell.gguf", Category.Development)]
    [InlineData(@"$Recycle.Bin\S-1\a.mp4", Category.Leftovers)]
    public void Ordnet_richtig_zu(string path, Category expected)
    {
        var report = Of(d => d.File(path, 50));
        Assert.Equal(expected, report.Categories.Single(c => c.Category != Category.Hidden).Category);
    }

    [Fact]
    public void Nennt_Spiele_beim_Namen()
    {
        var games = DemoDisk.Create(Now).Report().Categories.Single(c => c.Category == Category.Games);
        Assert.Equal("Baldurs Gate 3", games.Items[0].Name);
        Assert.Equal(129000 * MB, games.Items[0].Size);
    }

    [Fact]
    public void Node_modules_nur_neben_einem_eigenen_Projekt()
    {
        var report = Of(d => d
            .File(@"Users\A\Projekt\node_modules\a.js", 50).File(@"Users\A\Projekt\package.json", 0.001)
            .File(@"Users\A\Ohne\node_modules\a.js", 50)
            .File(@"werkzeuge\node_modules\npm\node_modules\a.js", 50).File(@"werkzeuge\node_modules\npm\package.json", 0.001)
            .File(@"Users\A\AppData\Local\Programs\App\node_modules\a.js", 50).File(@"Users\A\AppData\Local\Programs\App\package.json", 0.001));
        var finding = Assert.Single(report.Findings);
        Assert.Contains("Projekt", Assert.Single(finding.Targets).Path);
    }

    [Fact]
    public void Windows_wird_nie_zum_Loeschen_angeboten()
    {
        foreach (var finding in DemoDisk.Create(Now).Report().Findings)
        {
            Assert.NotEqual(Safety.Keep, finding.Rule.Safety);
            if (finding.Rule.Action != ActionKind.Delete) continue;
            foreach (var target in finding.Targets)
                Assert.DoesNotContain("System32", target.Path);
        }
    }

    [Fact]
    public void Alte_Downloads_und_vergessene_Dateien()
    {
        var report = Of(d => d.File(@"Users\A\Downloads\alt.iso", 900, 500).File(@"Users\A\Downloads\neu.iso", 900, 3)
            .File(@"Users\A\Videos\alt.mp4", 900, 500).File(@"Users\A\Videos\neu.mp4", 900, 3));
        Assert.EndsWith("alt.iso", Assert.Single(report.Findings.Single(f => f.Rule == Analyzer.OldDownloads).Targets).Path);
        Assert.EndsWith("alt.mp4", Assert.Single(report.Findings.Single(f => f.Rule == Analyzer.ForgottenFiles).Targets).Path);
    }

    [Fact]
    public void Mehrfach_verlinkte_Dateien_zaehlen_einmal_und_nicht_bei_WinSxS()
    {
        var report = Of(d => d.File(@"Windows\WinSxS\x\a.dll", 100, id: 7).File(@"Windows\System32\a.dll", 100, id: 7).File(@"Windows\WinSxS\x\nur.dll", 10, id: 8));
        Assert.Equal(110 * MB, report.Root.Size);
        Assert.Equal(10 * MB, Find(report.Root, @"Windows\WinSxS").Size);
    }

    [Fact]
    public void Was_fehlt_wird_ehrlich_genannt()
    {
        var disk = new DemoDisk(Now).File("a.bin", 100).Deny("System Volume Information");
        var report = disk.Report(total: 1000 * MB, free: 600 * MB);
        Assert.Equal(300 * MB, report.Categories.Single(c => c.Category == Category.Hidden).Size);
        Assert.Equal(1, report.DeniedFolders);
    }

    [Fact]
    public void Erklaert_bekannte_und_unbekannte_Ordner()
    {
        var root = DemoDisk.Create(Now).Report().Root;
        Assert.Equal(Safety.Keep, Analyzer.Explain(Find(root, @"Windows\WinSxS")).Safety);
        Assert.Contains("Baldurs Gate 3", Analyzer.Explain(Find(root, @"Program Files (x86)\Steam\steamapps\common\Baldurs Gate 3\Data")).What);
        Assert.Equal("Gehört zu „Baldurs Gate 3“ in „Steam-Spiele“.", Analyzer.Explain(Find(root, @"Program Files (x86)\Steam\steamapps\common\Baldurs Gate 3\Data").Files[0]).What);
        Assert.Contains("Videos", Analyzer.Explain(Find(root, @"Users\Alex\Videos\Urlaub Norwegen")).What);
        Assert.Contains("kennt diesen Ordner nicht", Analyzer.Explain(Find(root, @"Users\Alex\Projekte")).Consequence);
    }

    [Theory]
    [InlineData(0, "0 Byte")]
    [InlineData(1024, "1 KB")]
    [InlineData(1536L * MB, "1,5 GB")]
    [InlineData(250L * 1024 * MB, "250 GB")]
    [InlineData(1024L * 1024 * MB, "1,0 TB")]
    public void Groessen_sind_lesbar(long bytes, string text) => Assert.Equal(text, Texts.Size(bytes));
}
