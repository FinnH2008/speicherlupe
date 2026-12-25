using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using Speicherlupe.App.Views;
using Speicherlupe.Core;

namespace Speicherlupe.App;

public partial class MainWindow : Window
{
    private readonly Session _session;
    private readonly UpdateService _updates = new();
    private readonly StartView _start;
    private readonly ScanView _scan;
    private readonly OverviewView _overview;
    private readonly CleanupView _cleanup;
    private readonly FoldersView _folders;
    private readonly FilesView _files;
    private readonly SettingsView _settings;

    public MainWindow(Session session)
    {
        InitializeComponent();
        _session = session;
        _start = new(session);
        _scan = new(session);
        _overview = new(session, this);
        _cleanup = new(session);
        _folders = new(session);
        _files = new(session);
        _settings = new(_updates);
        session.ReportChanged += ShowReport;
        session.Scanning += (path, progress) =>
        {
            NavList.IsEnabled = DriveButton.IsEnabled = path is null;
            NavSettings.IsEnabled = path is null;
            if (path is not null) { _scan.Start(path, progress!); Page.Content = _scan; }
            else { _scan.Stop(); if (session.Report is null) ShowStart(); else if (Page.Content == _scan) Go(NavOverview); }
        };
        session.Busy += text =>
        {
            BusyLayer.Visibility = text is null ? Visibility.Collapsed : Visibility.Visible;
            BusyText.Text = text ?? "";
        };
        Look.Changed += () => { if (session.Report is not null) FillViews(); };
        _updates.PropertyChanged += (_, _) =>
        {
            if (_updates.Ready is not { } version) return;
            UpdateButton.Content = $"Update {version} einspielen";
            UpdateButton.Visibility = Visibility.Visible;
        };
        if (!session.IsDemo) _ = _updates.RunAsync();
        ShowReport();
    }

    private void ShowStart()
    {
        foreach (var nav in NavList.Children.OfType<RadioButton>()) nav.IsChecked = false;
        NavSettings.IsChecked = false;
        _start.Fill();
        Page.Content = _start;
    }

    private void ShowReport()
    {
        var report = _session.Report;
        NavList.Visibility = report is null ? Visibility.Collapsed : Visibility.Visible;
        DriveName.Text = report is null ? "Speicherlupe" : report.WholeVolume
            ? $"{report.Volume!.Label} ({report.Volume.Root.TrimEnd('\\')})".Trim() : System.IO.Path.GetFileName(report.Root.Name.TrimEnd('\\'));
        DriveFree.Text = report is null ? "Laufwerk auswählen" : report.Volume is { } volume ? $"{Texts.Size(volume.Free)} frei" : report.Root.Name;
        if (report is null) { ShowStart(); return; }
        FillViews();
        if (Page.Content == _start || Page.Content == _scan) Go(NavOverview);
    }

    private void FillViews()
    {
        var report = _session.Report!;
        _overview.Fill(report);
        _cleanup.Fill(report);
        _folders.Fill(report);
        _files.Fill(report);
    }

    private void Go(RadioButton nav)
    {
        if (nav.IsChecked == true) OnNav(nav, new());
        else nav.IsChecked = true;
    }

    private void OnNav(object sender, RoutedEventArgs e) =>
        Page.Content = sender == NavOverview ? _overview : sender == NavCleanup ? _cleanup : sender == NavFolders ? _folders : sender == NavFiles ? _files : _settings;

    private void OnDrives(object sender, RoutedEventArgs e) => ShowStart();

    public void GoCleanup() => Go(NavCleanup);
    public void GoOverview() => Go(NavOverview);
    public void GoFiles() => Go(NavFiles);
    public void GoSettings() => Go(NavSettings);

    public void GoFolder(DirNode folder, FileEntry? file = null)
    {
        _folders.Open(folder, file);
        Go(NavFolders);
    }

    public void GoCleanup(Finding finding) { _cleanup.Reveal(finding); GoCleanup(); }

    private void OnUpdate(object sender, RoutedEventArgs e)
    {
        if (Elevation.IsAdmin) { MessageBox.Show("Das Update wird eingespielt, sobald du die Speicherlupe ohne Administratorrechte startest und wieder beendest.", "Speicherlupe"); return; }
        _restart = true;
        Close();
    }

    private bool _restart;

    protected override void OnClosing(CancelEventArgs e)
    {
        // Mitten im Löschen nicht abbrechen.
        if (BusyLayer.Visibility == Visibility.Visible) e.Cancel = true;
        _session.Cancel();
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        if (_restart || Settings.Current.AutomaticUpdates) _updates.InstallOnExit(_restart);
    }
}
