using System.Runtime.CompilerServices;
using Speicherlupe.Core;

namespace Speicherlupe.Core.Tests;

public class NewsTests
{
    private static Version Current => new(typeof(News).Assembly.GetName().Version!.ToString(3));

    [Fact]
    public void Jede_Version_hat_Neuigkeiten_und_einen_Eintrag_im_Aenderungstext()
    {
        Assert.Equal(Current, News.All[0].Version);
        Assert.Equal(News.All.OrderByDescending(e => e.Version), News.All);
        Assert.All(News.All, e => Assert.NotEmpty(e.Points));
        Assert.Equal($"## {Current}", File.ReadLines(Path.Combine(Root(), "CHANGELOG.md")).First(l => l.StartsWith("## ", StringComparison.Ordinal)));
    }

    [Fact]
    public void Zeigt_nur_was_seit_dem_letzten_Mal_dazukam()
    {
        Assert.Empty(News.Since(Current, Current));
        Assert.Equal([new Version(1, 1, 0)], News.Since(new(1, 0, 1), new(1, 1, 0)).Select(e => e.Version));
        Assert.Equal(2, News.Since(null, new(1, 1, 0)).Count);
        Assert.Single(News.Since(new(1, 0, 0), new(1, 0, 1)));
    }

    private static string Root([CallerFilePath] string file = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!, "..", ".."));
}
