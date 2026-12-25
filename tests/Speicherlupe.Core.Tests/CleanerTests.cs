using Speicherlupe.Core;

namespace Speicherlupe.Core.Tests;

public sealed class CleanerTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("speicherlupe-").FullName;
    private readonly Cleaner _free = new(_ => null);

    public void Dispose() => Directory.Delete(_root, true);

    private string Put(string path, int size = 10)
    {
        var full = Path.Combine(_root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllBytes(full, new byte[size]);
        return full;
    }

    [Theory]
    [InlineData(@"C:\")]
    [InlineData(@"C:\Windows")]
    [InlineData(@"c:\windows\system32\drivers")]
    [InlineData(@"C:\Windows\WinSxS\x")]
    [InlineData(@"C:\Windows\Temp")]
    [InlineData(@"C:\Windows\Temp\..\System32")]
    [InlineData(@"C:\Windows.\System32")]
    [InlineData(@"C:\WINDOW~1\System32")]
    [InlineData(@"C:\PROGRA~1")]
    [InlineData(@"C:\Program Files\App")]
    [InlineData(@"C:\ProgramData\Microsoft")]
    [InlineData(@"C:\Users")]
    [InlineData(@"C:\Users\A")]
    [InlineData(@"C:\Users\A\Documents")]
    [InlineData(@"C:\Users\A\AppData")]
    [InlineData(@"C:\Users\A\AppData\Local")]
    [InlineData(@"C:\Users\A\AppData\Local\Microsoft")]
    [InlineData(@"C:\Users\A\OneDrive - Firma")]
    [InlineData(@"C:\Users\A\.ssh\id_ed25519")]
    [InlineData(@"C:\pagefile.sys")]
    [InlineData(@"\\server\freigabe\x")]
    [InlineData(@"\\?\C:\Windows")]
    [InlineData("")]
    [InlineData("Windows")]
    public void Gesperrt(string path) => Assert.NotNull(Protector.WhyNot(path));

    [Theory]
    [InlineData(@"C:\Windows\Temp\a.tmp")]
    [InlineData(@"C:\Users\A\AppData\Local\Temp\x")]
    [InlineData(@"C:\Users\A\Downloads\film.mp4")]
    [InlineData(@"C:\Users\A\Videos\Urlaub")]
    [InlineData(@"D:\Filme")]
    public void Erlaubt(string path) => Assert.Null(Protector.WhyNot(path));

    [Fact]
    public void Loescht_und_zaehlt()
    {
        Put("weg/a", 100); Put("weg/b/c", 50); var stay = Put("bleibt/d");
        var result = _free.DeleteForever([Path.Combine(_root, "weg")]);
        Assert.Equal(150, result.Bytes);
        Assert.Equal(0, result.Skipped);
        Assert.False(Directory.Exists(Path.Combine(_root, "weg")));
        Assert.True(File.Exists(stay));
    }

    [Fact]
    public void Folgt_keinem_Verweis()
    {
        var precious = Put("wichtig/foto.jpg");
        Put("weg/a");
        try { Directory.CreateSymbolicLink(Path.Combine(_root, "weg", "verweis"), Path.Combine(_root, "wichtig")); }
        catch (IOException) { return; } // Windows ohne Entwicklermodus
        catch (UnauthorizedAccessException) { return; }

        _free.DeleteForever([Path.Combine(_root, "weg")]);
        Assert.True(File.Exists(precious));

        Directory.CreateSymbolicLink(Path.Combine(_root, "umweg"), Path.Combine(_root, "wichtig"));
        var result = _free.DeleteForever([Path.Combine(_root, "umweg", "foto.jpg")]);
        Assert.Equal(1, result.Skipped);
        Assert.True(File.Exists(precious));
    }

    [Fact]
    public void Gesperrtes_bleibt_auch_beim_Loeschen_liegen()
    {
        var file = Put("a");
        var result = new Cleaner(_ => "Nein.").DeleteForever([file]);
        Assert.Equal("Nein.", result.Problem);
        Assert.True(File.Exists(file));
    }

    [Fact]
    public void Junge_temporaere_Dateien_bleiben()
    {
        var folder = new DirNode(_root, null);
        Put("a.tmp");
        var rule = KnowledgeBase.All.Single(r => r.Id == "temp-user");
        Assert.Empty(_free.Expand(new(folder, null), rule, DateTime.UtcNow));
        Assert.Single(_free.Expand(new(folder, null), rule, DateTime.UtcNow.AddDays(2)));
    }

    [Fact]
    public void Jeder_Loeschvorschlag_ist_auch_erlaubt()
    {
        foreach (var rule in KnowledgeBase.All.Where(r => r.Action == ActionKind.Delete))
        {
            foreach (var folder in rule.Folders)
            {
                var path = @"C:\" + folder.Replace(@"**\", @"Eigenes\").Replace("*", "x") + (rule.NeedsSibling is null ? @"\inhalt" : "");
                Assert.True(Protector.WhyNot(path) is null, path);
            }
            foreach (var file in rule.FilePaths) Assert.Null(Protector.WhyNot(@"C:\" + file));
        }
    }

    [Fact]
    public void Papierkorb_nimmt_Dateien_und_Ordner()
    {
        if (!OperatingSystem.IsWindows()) return;
        var file = Put("a.txt", 100);
        Put("ordner/b.txt", 50);
        Assert.Equal(new CleanResult(2, 150, 0, null), ToBin(file, Path.Combine(_root, "ordner")));
        Assert.False(File.Exists(file));
    }

    [Fact]
    public void Eine_benutzte_Datei_haelt_den_Rest_nicht_auf()
    {
        if (!OperatingSystem.IsWindows()) return;
        string[] files = [Put("1"), Put("2"), Put("3")];
        using (new FileStream(files[0], FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.Equal(new CleanResult(2, 20, 1, null), ToBin(files));
        Assert.True(File.Exists(files[0]));
    }

    private CleanResult? ToBin(params string[] paths)
    {
        if (!OperatingSystem.IsWindows()) return null;
        CleanResult? result = null;
        var thread = new Thread(() => { if (OperatingSystem.IsWindows()) result = _free.MoveToBin(paths, 0); });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        return result;
    }
}
