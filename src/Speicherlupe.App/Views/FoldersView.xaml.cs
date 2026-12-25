using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Speicherlupe.Core;

namespace Speicherlupe.App.Views;

public sealed record EntryRow(string Name, string Note, string Glyph, long Bytes, double Share, DirNode? Folder, FileEntry? File)
{
    public string Tip => File?.Path ?? Name;
    public string Size => Texts.Size(Bytes);
    public string Enter => Folder is { } folder && (folder.Folders.Count > 0 || folder.Files.Count > 0) ? "\uE76C" : "";
    public Visibility HasNote => Note.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    public string Spoken => $"{Name}, {Size}, {Note}";

    public static string GlyphOf(FileKind kind) => kind switch
    {
        FileKind.Video => "\uE714",
        FileKind.Image => "\uEB9F",
        FileKind.Audio => "\uE8D6",
        FileKind.Archive => "\uF012",
        FileKind.Installer or FileKind.Program => "\uECAA",
        FileKind.DiskImage => "\uE958",
        _ => "\uE8A5",
    };
}

public sealed record Crumb(string Name, DirNode Folder, string Arrow)
{
    public override string ToString() => Name;
}

public partial class FoldersView : UserControl
{
    private DirNode? _root, _at;

    public FoldersView(Session session)
    {
        InitializeComponent();
        Detail.Use(session);
    }

    public void Fill(DiskReport report)
    {
        // Nach dem Löschen im selben Ordner bleiben, sofern es ihn noch gibt.
        var at = report.Root;
        if (_root == report.Root && _at is not null)
            foreach (var name in Names(_at))
                if (at.Folders.Find(f => f.Name == name) is { } next) at = next; else break;
        _root = report.Root;
        Open(at);
    }

    private static IEnumerable<string> Names(DirNode node)
    {
        var names = new Stack<string>();
        for (var at = node; at.Parent is not null; at = at.Parent) names.Push(at.Name);
        return names;
    }

    public void Open(DirNode folder, FileEntry? file = null)
    {
        var previous = _at;
        _at = folder;
        var crumbs = new Stack<Crumb>();
        for (var at = folder; at is not null; at = at.Parent) crumbs.Push(new(at.Name.TrimEnd('\\'), at, at == folder ? "" : "\uE76C"));
        Crumbs.ItemsSource = crumbs;
        UpButton.IsEnabled = folder.Parent is not null;

        var most = Math.Max(1, Math.Max(folder.Folders.Count > 0 ? folder.Folders.Max(f => f.Size) : 0, folder.Files.Count > 0 ? folder.Files.Max(f => f.Size) : 0));
        var rows = folder.Folders.Select(f => new EntryRow(f.Name, NoteOf(f), f.Problem == ScanProblem.Denied ? "\uE72E" : "\uE8B7", f.Size, (double)f.Size / most, f, null))
            .Concat(folder.Files.Select(f => new EntryRow(f.Name, f.Rule?.Title ?? "", EntryRow.GlyphOf(f.Kind), f.Size, (double)f.Size / most, null, f)))
            .OrderByDescending(r => r.Bytes).ThenBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        var small = folder.Small.Sum(s => s.Size);
        var count = folder.Small.Sum(s => (long)s.Count);
        if (count > 0) rows.Add(new(Texts.Count(count, "kleine Datei", "kleine Dateien"), "Unter 1 MB je Datei", "\uE8A5", small, Math.Min(1, (double)small / most), null, null));
        Entries.ItemsSource = rows;
        var select = file is not null ? rows.Find(r => r.File == file) : rows.Find(r => r.Folder is not null && r.Folder == previous);
        Entries.SelectedItem = select;
        if (select is not null) Entries.ScrollIntoView(select);
        else Detail.Show(folder, null);
    }

    private static string NoteOf(DirNode folder)
    {
        if (folder.Problem == ScanProblem.Denied) return "Nicht lesbar ohne Administratorrechte";
        if (folder.Problem == ScanProblem.Failed) return "Hat nicht geantwortet und wurde übersprungen";
        return folder.Rule is { } rule && !rule.Title.Equals(folder.Name, StringComparison.OrdinalIgnoreCase) ? rule.Title : "";
    }

    private void OnSelect(object sender, SelectionChangedEventArgs e)
    {
        if (Entries.SelectedItem is EntryRow row && (row.Folder is not null || row.File is not null)) Detail.Show(row.Folder, row.File);
        else if (_at is not null) Detail.Show(_at, null);
    }

    private void Enter() { if (Entries.SelectedItem is EntryRow { Folder: { } folder, Enter.Length: > 0 }) Open(folder); }

    private void OnDouble(object sender, MouseButtonEventArgs e) => Enter();
    private void OnUp(object sender, RoutedEventArgs e) { if (_at?.Parent is { } parent) Open(parent); }
    private void OnCrumb(object sender, RoutedEventArgs e) => Open(((Crumb)((FrameworkElement)sender).DataContext).Folder);

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Right) { Enter(); e.Handled = true; }
        else if (e.Key is Key.Back or Key.Left) { OnUp(this, e); e.Handled = true; }
    }
}
