using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Speicherlupe.Core;

namespace Speicherlupe.Core.Tests;

public class ScannerTests
{
    [Fact]
    public void Liest_echte_Ordner_und_nach_dem_Loeschen_neu()
    {
        var root = Directory.CreateTempSubdirectory("speicherlupe-").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "a", "b"));
            File.WriteAllBytes(Path.Combine(root, "a", "gross.mp4"), RandomNumberGenerator.GetBytes(3 << 20));
            for (var i = 0; i < 500; i++) File.WriteAllBytes(Path.Combine(root, "a", "b", $"kleine-datei-mit-langem-namen-{i}.txt"), new byte[8192]);
            var scanner = new Scanner();
            var tree = scanner.Scan(root);
            Assert.Equal(501, tree.FileCount);
            Assert.Equal((3 << 20) + 500 * 8192, tree.Size);

            var b = tree.Folders[0].Folders[0];
            Directory.Delete(b.Path, true);
            Tree.Refresh(b, scanner);
            Tree.Recount(tree);
            Assert.Equal(3 << 20, tree.Size);
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void Findet_einen_neu_entstandenen_Papierkorb()
    {
        var root = Directory.CreateTempSubdirectory("speicherlupe-").FullName;
        try
        {
            var scanner = new Scanner();
            var tree = scanner.Scan(root);
            Tree.RefreshBin(tree, scanner);
            Assert.Empty(tree.Folders);
            Directory.CreateDirectory(Path.Combine(root, "$Recycle.Bin"));
            File.WriteAllBytes(Path.Combine(root, "$Recycle.Bin", "$R1.bin"), RandomNumberGenerator.GetBytes(2 << 20));
            for (var i = 0; i < 2; i++) Tree.RefreshBin(tree, scanner);
            Tree.Recount(tree);
            Assert.Equal(2 << 20, Assert.Single(tree.Folders).Size);
        }
        finally { Directory.Delete(root, true); }
    }

    /// <summary>Liest wie gewohnt, bleibt aber bei einem Ordner hängen.</summary>
    private sealed class Stuck(DemoDisk disk, string at, ManualResetEventSlim release) : IDirectoryReader
    {
        public void Read(string path, List<RawEntry> into)
        {
            if (path.EndsWith(at, StringComparison.Ordinal)) release.Wait();
            disk.Read(path, into);
        }
    }

    [Fact]
    public void Ein_haengender_Ordner_haelt_die_Analyse_nicht_auf()
    {
        using var release = new ManualResetEventSlim();
        var disk = new DemoDisk(DateTime.UtcNow).File("klemmt\\a.bin", 5).File("gut\\b.bin", 7);
        var progress = new ScanProgress();
        var root = new Scanner(new Stuck(disk, "klemmt", release), TimeSpan.FromMilliseconds(300)).Scan(@"C:\", progress);
        Assert.Equal(7 << 20, root.Size);
        Assert.Equal(1, progress.Skipped);
        Assert.Equal(ScanProblem.Failed, root.Folders.Single(f => f.Name == "klemmt").Problem);
        // Antwortet der Ordner doch noch, darf er den fertigen Baum nicht mehr ändern.
        release.Set();
        Thread.Sleep(100);
        Assert.Empty(root.Folders.Single(f => f.Name == "klemmt").Files);
    }

    [Fact]
    public async Task Abbrechen_wirkt_auch_bei_einem_haengenden_Ordner()
    {
        using var release = new ManualResetEventSlim();
        using var cancel = new CancellationTokenSource();
        var disk = new DemoDisk(DateTime.UtcNow).File("klemmt\\a.bin", 5);
        var scan = Task.Run(() => new Scanner(new Stuck(disk, "klemmt", release)).Scan(@"C:\", null, cancel.Token));
        await Task.Delay(100);
        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => scan.WaitAsync(TimeSpan.FromSeconds(5)));
        release.Set();
    }

    [Fact]
    public void Laesst_sich_abbrechen()
    {
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => new Scanner(DemoDisk.Create(DateTime.UtcNow)).Scan(@"C:\", null, cancel.Token));
    }

    /// <summary>Die wichtigste Probe: Auf einem echten Windows muss die Rechnung aufgehen.</summary>
    [Fact]
    public void Erklaert_die_echte_Systemplatte()
    {
        if (!OperatingSystem.IsWindows() || Environment.GetEnvironmentVariable("CI") is null) return;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var volume = VolumeInfo.Of(@"C:\")!;
        var progress = new ScanProgress();
        var root = new Scanner().Scan(@"C:\", progress);
        var scanned = watch.Elapsed;
        var report = Analyzer.Analyze(root, volume, DateTime.UtcNow);
        var analyzed = watch.Elapsed - scanned;
        watch.Restart();
        new Scanner().Scan(@"C:\");
        var again = watch.Elapsed;
        var text = $"{progress.Files:N0} Dateien in {scanned.TotalSeconds:0.0} s, beim zweiten Mal {again.TotalSeconds:0.0} s, Auswertung {analyzed.TotalSeconds:0.0} s, " +
            $"belegt {Texts.Size(volume.Used)}, gefunden {Texts.Size(root.Size)}, gesperrt {report.DeniedFolders}\n{report.Headline}. {report.Answer}\n" +
            string.Join("\n", report.Categories.Select(c => $"  {c.Title}: {Texts.Size(c.Size)} – {string.Join(", ", c.Items.Take(4).Select(i => $"{i.Name} {Texts.Size(i.Size)}"))}")) + "\n" +
            string.Join("\n", report.Findings.Select(f => $"  [{f.Rule.Safety}] {f.Rule.Title}: {Texts.Size(f.Size)}"));
        if (Environment.GetEnvironmentVariable("SPEICHERLUPE_PROBE") is { } file) File.WriteAllText(file, text);
        var share = (double)root.Size / volume.Used;
        Assert.True(share is > 0.9 and < 1.05, text);
    }
}

public sealed class UpdaterTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("speicherlupe-").FullName;
    private static readonly byte[] Setup = [1, 2, 3, 4];

    public void Dispose() => Directory.Delete(_folder, true);

    private sealed class Answer(string release) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            { Content = request.RequestUri!.Host == "feed.test" ? new StringContent(release) : new ByteArrayContent(Setup) });
    }

    private static string Release(string tag, string? digest) => JsonSerializer.Serialize(new
    {
        tag_name = tag,
        assets = new[] { new { name = "Speicherlupe-Setup-9.0.0.exe", size = 4, digest = digest ?? "", browser_download_url = "https://datei.test/x.exe" } },
    });

    private static string Right => "sha256:" + Convert.ToHexStringLower(SHA256.HashData(Setup));

    private Updater Make(string release, string current = "1.0.0") =>
        new(new HttpClient(new Answer(release)), new("https://feed.test/"), Version.Parse(current), _folder);

    [Fact]
    public async Task Laedt_eine_neue_Version_und_prueft_sie()
    {
        var updater = Make(Release("v9.0.0", Right));
        Assert.Equal(new Version(9, 0, 0), (await updater.LookAsync())!.Version);
        var file = updater.VerifiedFile();
        Assert.NotNull(file);
        File.WriteAllBytes(file, [9]);
        Assert.Null(updater.VerifiedFile());
    }

    [Fact]
    public async Task Nimmt_keine_falsche_Datei_an() =>
        await Assert.ThrowsAsync<InvalidDataException>(() => Make(Release("v9.0.0", "sha256:" + new string('0', 64))).LookAsync());

    [Theory]
    [InlineData("v1.0.0")]
    [InlineData("v0.9.0")]
    [InlineData("v9.0.0-beta")]
    public async Task Bleibt_wenn_nichts_Neueres_da_ist(string tag) => Assert.Null(await Make(Release(tag, Right)).LookAsync());

    [Fact]
    public async Task Ohne_Pruefsumme_kein_Update() => Assert.Null(await Make(Release("v9.0.0", null)).LookAsync());
}
