using System.Windows;
using System.Windows.Controls;
using Speicherlupe.Core;

namespace Speicherlupe.App.Views;

public partial class FilesView : UserControl
{
    private DiskReport? _report;
    private FileKind? _kind;

    public FilesView(Session session)
    {
        InitializeComponent();
        Detail.Use(session);
    }

    public void Fill(DiskReport report)
    {
        _report = report;
        var kinds = report.LargestFiles.Select(f => f.Kind).Distinct().Order().ToList();
        if (_kind is { } gone && !kinds.Contains(gone)) _kind = null;
        var choices = new List<KeyValuePair<FileKind?, string>> { new(null, "Alle Dateiarten") };
        choices.AddRange(kinds.Select(k => new KeyValuePair<FileKind?, string>(k, FileKinds.Label(k))));
        Kind.ItemsSource = choices;
        Kind.SelectedIndex = choices.FindIndex(c => c.Key == _kind);
        ShowFiles();
    }

    private void ShowFiles()
    {
        var files = _report!.LargestFiles.Where(f => _kind is null || f.Kind == _kind).ToList();
        var most = Math.Max(1, files.Count > 0 ? files[0].Size : 0);
        var rows = files.Select(f => new EntryRow(f.Name, f.Rule?.Title ?? Place(f.Folder), EntryRow.GlyphOf(f.Kind), f.Size, (double)f.Size / most, null, f)).ToList();
        Entries.ItemsSource = rows;
        Sum.Text = $"{Texts.Count(files.Count, "Datei", "Dateien")} mit zusammen {Texts.Size(files.Sum(f => f.Size))}";
        Detail.Visibility = rows.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (rows.Count > 0) Entries.SelectedIndex = 0;
    }

    /// <summary>Die letzten beiden Ordner sagen mehr als der Anfang des Pfads.</summary>
    private static string Place(DirNode folder) =>
        folder.Parent is { Parent: not null } parent ? $"{parent.Name} › {folder.Name}" : folder.Name;

    private void OnFilter(object sender, SelectionChangedEventArgs e)
    {
        if (Kind.SelectedItem is not KeyValuePair<FileKind?, string> choice || choice.Key == _kind || _report is null) return;
        _kind = choice.Key;
        ShowFiles();
    }

    private void OnSelect(object sender, SelectionChangedEventArgs e)
    {
        if (Entries.SelectedItem is EntryRow { File: { } file }) Detail.Show(null, file);
    }
}
