using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Speicherlupe.Core;

namespace Speicherlupe.App.Views;

public sealed record DriveRow(string Path, string Name, string Free, double Share, Brush Fill)
{
    public string Spoken => $"{Name}, {Free}";
    public override string ToString() => Spoken;
}

public partial class StartView : UserControl
{
    private readonly Session _session;

    public StartView(Session session)
    {
        InitializeComponent();
        _session = session;
        AdminHint.Visibility = Elevation.IsAdmin ? Visibility.Collapsed : Visibility.Visible;
        Look.Changed += Fill;
    }

    public void Fill()
    {
        IEnumerable<VolumeInfo> volumes = _session.IsDemo
            ? [new(@"C:\", "Windows", 510L << 30, 26L << 30), new(@"D:\", "Daten", 1863L << 30, 1204L << 30)]
            : DriveInfo.GetDrives().Where(d => d.DriveType is DriveType.Fixed or DriveType.Removable && d.IsReady)
                .Select(d => VolumeInfo.Of(d.Name)).OfType<VolumeInfo>();
        Drives.ItemsSource = volumes.Select(v => new DriveRow(v.Root,
            $"{(v.Label.Length > 0 ? v.Label : "Lokaler Datenträger")} ({v.Root.TrimEnd('\\')})",
            $"{Texts.Size(v.Free)} frei von {Texts.Size(v.Total)}", v.UsedShare,
            (Brush)FindResource(v.UsedShare >= 0.85 ? "Stop" : "Magnitude"))).ToList();
    }

    private void OnDrive(object sender, RoutedEventArgs e)
    {
        if (_session.IsDemo) _session.UseDemo();
        else _ = _session.ScanAsync(((DriveRow)((FrameworkElement)sender).DataContext).Path);
    }

    private void OnFolder(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Welchen Ordner soll die Speicherlupe untersuchen?" };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) _ = _session.ScanAsync(dialog.FolderName);
    }

    private void OnAdmin(object sender, RoutedEventArgs e)
    {
        if (Elevation.Restart(null)) Application.Current.Shutdown();
    }
}
