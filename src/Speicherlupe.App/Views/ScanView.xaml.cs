using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Speicherlupe.Core;

namespace Speicherlupe.App.Views;

public partial class ScanView : UserControl
{
    private readonly Session _session;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(120) };
    private ScanProgress _progress = new();
    private long _expected;
    private readonly System.Diagnostics.Stopwatch _watch = new();

    public ScanView(Session session)
    {
        InitializeComponent();
        _session = session;
        _timer.Tick += (_, _) => Tick();
    }

    public void Start(string path, ScanProgress progress)
    {
        _progress = progress;
        var volume = VolumeInfo.Of(path);
        _expected = volume is not null && volume.Root.Equals(path, StringComparison.OrdinalIgnoreCase) ? volume.Used : 0;
        Title.Text = $"{path.TrimEnd('\\')} wird untersucht";
        Bar.IsIndeterminate = _expected == 0;
        _watch.Restart();
        Tick();
        _timer.Start();
    }

    public void Stop() => _timer.Stop();

    private void Tick()
    {
        var share = _expected > 0 ? Math.Min(1, (double)_progress.Bytes / _expected) : 0;
        Bar.Value = share;
        Found.Text = $"{Texts.Count(_progress.Files, "Datei", "Dateien")}, {Texts.Size(_progress.Bytes)}";
        Details.Text = $"Läuft seit {(int)_watch.Elapsed.TotalMinutes}:{_watch.Elapsed.Seconds:00} Minuten, noch {Texts.Count(_progress.OpenFolders, "bekannter Ordner", "bekannte Ordner")}"
            + (_progress.Skipped > 0 ? $", {_progress.Skipped} übersprungen" : "");
        Current.Text = _progress.WaitingFor is { } slow ? "Wartet auf: " + slow : _progress.Current;
        Hint.Visibility = share > 0.85 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnCancel(object sender, RoutedEventArgs e) => _session.Cancel();
}
