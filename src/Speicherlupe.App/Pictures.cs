using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Speicherlupe.App.Views;
using Speicherlupe.Core;

namespace Speicherlupe.App;

/// <summary>Bilder aller Seiten mit erfundenen Daten, für die Anleitung und zum Prüfen beim Bauen.</summary>
internal static class Pictures
{
    public static async Task TakeAsync(MainWindow window, Session session, string folder)
    {
        Directory.CreateDirectory(folder);
        async Task Take(string name, FrameworkElement? what = null)
        {
            await Task.Delay(350);
            await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            what ??= (FrameworkElement)window.Content;
            var bitmap = new RenderTargetBitmap((int)(what.ActualWidth * 1.5), (int)(what.ActualHeight * 1.5), 144, 144, PixelFormats.Pbgra32);
            bitmap.Render(what);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var file = File.Create(Path.Combine(folder, name + ".png"));
            encoder.Save(file);
        }

        foreach (var theme in new[] { ThemeChoice.Light, ThemeChoice.Dark })
        {
            var suffix = theme == ThemeChoice.Light ? "hell" : "dunkel";
            session.Clear();
            Look.Apply(theme);
            await Take("1-start-" + suffix);
            session.UseDemo();
            window.GoOverview();
            await Take("2-warum-" + suffix);
            window.GoCleanup();
            await Take("3-platz-" + suffix);
            var cleanup = (CleanupView)window.Page.Content;
            cleanup.OpenForPicture("downloads-old");
            await Take("4-platz-offen-" + suffix);
            window.GoFolder(session.Report!.Root);
            await Take("5-ordner-" + suffix);
            window.GoFolder(session.Report!.Root.Folders.Single(f => f.Name == "Windows").Folders.Single(f => f.Name == "WinSxS"));
            await Take("6-erklaert-" + suffix);
            window.GoFiles();
            await Take("7-dateien-" + suffix);
            window.GoSettings();
            await Take("8-einstellungen-" + suffix);
            var finding = session.Report.Findings[0];
            var dialog = new ConfirmDialog([.. finding.Targets.Select(t => (t, (Rule?)finding.Rule))]) { Owner = window };
            dialog.Show();
            await Take("9-frage-" + suffix, (FrameworkElement)dialog.Content);
            dialog.Close();
            var news = new NewsDialog(News.All) { Owner = window };
            news.Show();
            await Take("10-neu-" + suffix, (FrameworkElement)news.Content);
            news.Close();
        }
        Environment.Exit(0);
    }
}
