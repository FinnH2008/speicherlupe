using System.ComponentModel;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows;
using Speicherlupe.Core;

namespace Speicherlupe.App;

public abstract class Notifier : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    protected void Tell([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new(name));
    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        Tell(name);
        return true;
    }
}

/// <summary>Der Zustand der App: letzte Analyse, laufende Arbeit und Updates.</summary>
public sealed class Session(bool isDemo) : Notifier
{
    private readonly Scanner _scanner = new();
    private CancellationTokenSource? _cancel;
    private DiskReport? _report;

    public bool IsDemo { get; } = isDemo;
    public static Version Version { get; } = Assembly.GetExecutingAssembly().GetName().Version ?? new(1, 0, 0);

    public DiskReport? Report { get => _report; private set { _report = value; Tell(); ReportChanged?.Invoke(); } }
    public event Action? ReportChanged;
    /// <summary>Pfad der laufenden Analyse oder <c>null</c>.</summary>
    public event Action<string?, ScanProgress?>? Scanning;
    public event Action<string?>? Busy;
    public bool IsWorking { get; private set; }

    public void UseDemo() => Report = DemoDisk.Create(DateTime.UtcNow).Report();
    public void Clear() => Report = null;

    public async Task ScanAsync(string path)
    {
        if (IsWorking) return;
        IsWorking = true;
        var cancel = _cancel = new CancellationTokenSource();
        var progress = new ScanProgress();
        Scanning?.Invoke(path, progress);
        try
        {
            var report = await Task.Run(() =>
            {
                var root = _scanner.Scan(path, progress, cancel.Token);
                return Analyzer.Analyze(root, VolumeInfo.Of(path), DateTime.UtcNow);
            }, cancel.Token);
            Report = report;
        }
        catch (OperationCanceledException) { }
        catch (IOException e) { MessageBox.Show(e.Message, "Speicherlupe", MessageBoxButton.OK, MessageBoxImage.Warning); }
        finally
        {
            IsWorking = false;
            _cancel = null;
            cancel.Dispose();
            Scanning?.Invoke(null, null);
        }
    }

    public void Cancel() => _cancel?.Cancel();

    /// <summary>Löscht und rechnet danach nur die betroffenen Ordner neu.</summary>
    public async Task<CleanResult?> CleanAsync(IReadOnlyList<(Target Target, Rule? Rule)> what, bool forever, nint window)
    {
        if (IsWorking || Report is not { } report) return null;
        if (IsDemo) return new(0, 0, 0, "Das ist nur eine Vorführung. Es wurde nichts gelöscht.");
        IsWorking = true;
        Busy?.Invoke(forever ? "Wird gelöscht …" : "Wird in den Papierkorb verschoben …");
        try
        {
            var result = await OnShellThread(() =>
            {
                var cleaner = new Cleaner();
                var now = DateTime.UtcNow;
                var paths = what.SelectMany(w => cleaner.Expand(w.Target, w.Rule, now)).ToList();
                return forever ? cleaner.DeleteForever(paths) : cleaner.MoveToBin(paths, window);
            });
            Busy?.Invoke("Größen werden neu berechnet …");
            await RefreshAsync(report, what.Select(w => w.Target));
            return result;
        }
        finally { IsWorking = false; Busy?.Invoke(null); }
    }

    public async Task<bool> EmptyBinAsync(nint window)
    {
        if (IsWorking || IsDemo || Report is not { } report) return false;
        IsWorking = true;
        Busy?.Invoke("Papierkorb wird geleert …");
        try
        {
            var drive = Path.GetPathRoot(report.Root.Name)!;
            var done = await OnShellThread(() => Cleaner.EmptyBin(window, drive));
            await RefreshAsync(report, []);
            return done;
        }
        finally { IsWorking = false; Busy?.Invoke(null); }
    }

    private async Task RefreshAsync(DiskReport report, IEnumerable<Target> targets)
    {
        var root = report.Root;
        var changed = targets.ToList();
        Report = await Task.Run(() =>
        {
            foreach (var target in changed)
            {
                if (target.File is { } file) { if (!File.Exists(file.Path)) file.Folder.Files.Remove(file); }
                else Tree.Refresh(target.Folder!, _scanner);
            }
            if (root.Folders.Find(f => f.Name.Equals("$Recycle.Bin", StringComparison.OrdinalIgnoreCase)) is { } bin) Tree.Refresh(bin, _scanner);
            return Analyzer.Analyze(root, VolumeInfo.Of(root.Name), DateTime.UtcNow);
        });
    }

    /// <summary>Die Windows-Oberfläche verlangt für den Papierkorb einen eigenen Faden.</summary>
    private static Task<T> OnShellThread<T>(Func<T> work)
    {
        var done = new TaskCompletionSource<T>();
        var thread = new Thread(() =>
        {
            try { done.SetResult(work()); }
            catch (Exception e) { done.SetException(e); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task;
    }
}

/// <summary>Automatische Updates: im Hintergrund laden, beim Beenden einspielen.</summary>
public sealed class UpdateService : Notifier
{
    private readonly Updater _updater = new(new HttpClient { Timeout = TimeSpan.FromMinutes(20) }, Updater.Feed,
        new Version(Session.Version.ToString(3)), Path.Combine(Settings.Folder, "update"));
    private string _status = "";
    private bool _looking;

    public string Status { get => _status; private set => Set(ref _status, value); }
    public Version? Ready => _updater.Ready?.Version;

    public static bool IsInstalled => File.Exists(Path.Combine(AppContext.BaseDirectory, "unins000.exe"));

    public async Task RunAsync()
    {
        await Task.Delay(TimeSpan.FromSeconds(8));
        while (true)
        {
            if (Settings.Current.AutomaticUpdates && IsInstalled) await LookAsync();
            await Task.Delay(TimeSpan.FromHours(6));
        }
    }

    public async Task LookAsync()
    {
        if (_looking) return;
        _looking = true;
        Status = "Suche nach Updates …";
        try
        {
            var offer = await Task.Run(() => _updater.LookAsync(new Progress<double>(p => Status = $"Update wird geladen, {p:P0}")));
            Status = offer is null ? "Du hast die neueste Version." : $"Version {offer.Version} ist bereit und wird beim Beenden eingespielt.";
            Tell(nameof(Ready));
        }
        catch (InvalidDataException) { Status = "Die geladene Datei war beschädigt. Der nächste Versuch kommt später."; }
        catch (Exception e) when (e is HttpRequestException or IOException or OperationCanceledException or System.Text.Json.JsonException or UnauthorizedAccessException)
        { Status = "GitHub ist gerade nicht erreichbar."; }
        finally { _looking = false; }
    }

    /// <summary>Als Administrator nicht: Der Installer soll nur mit normalen Rechten laufen.</summary>
    public void InstallOnExit(bool restart = false)
    {
        if (!IsInstalled || Elevation.IsAdmin || _updater.VerifiedFile() is not { } file) return;
        var start = new System.Diagnostics.ProcessStartInfo(file) { UseShellExecute = false };
        foreach (var argument in new[] { "/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART", "/CLOSEAPPLICATIONS" }) start.ArgumentList.Add(argument);
        if (restart) start.ArgumentList.Add("/NEUSTART=1");
        try { System.Diagnostics.Process.Start(start); }
        catch (Win32Exception) { }
    }
}
