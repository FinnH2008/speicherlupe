using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Speicherlupe.Core;

namespace Speicherlupe.App.Views;

public sealed record ItemRow(string Name, string Size, double Share, Brush Fill, Item Item)
{
    public string Path => Item.Path;
    public string Spoken => $"{Name}, {Size}";
    public override string ToString() => Spoken;
}

public sealed class GroupRow : Notifier
{
    private bool _isOpen;
    public required Category Category { get; init; }
    public required string Title { get; init; }
    public required string Summary { get; init; }
    public required string Size { get; init; }
    public required string Share { get; init; }
    public required string Explanation { get; init; }
    public required string Rest { get; init; }
    public required Brush Fill { get; init; }
    public required IReadOnlyList<ItemRow> Items { get; init; }
    public required Visibility AdminButton { get; init; }
    public bool IsOpen { get => _isOpen; set { if (Set(ref _isOpen, value)) Tell(nameof(Arrow)); } }
    public string Arrow => IsOpen ? "\uE70E" : "\uE70D";
    public string Spoken => $"{Title}, {Size}, {Share}";
    public override string ToString() => Spoken;
}

public partial class OverviewView : UserControl
{
    private readonly Session _session;
    private readonly MainWindow _window;

    public OverviewView(Session session, MainWindow window)
    {
        InitializeComponent();
        _session = session;
        _window = window;
    }

    public void Fill(DiskReport report)
    {
        Headline.Text = report.Headline;
        Answer.Text = report.Answer;
        var total = Math.Max(1, report.Total);
        // Der Balken zeigt nur Belegtes, damit auch kleine Teile sichtbar bleiben.
        Bar.Show([.. report.Categories.Select(c => new Segment(c.Title, c.Size, (double)c.Size / total, Look.Series(c.Category)))]);
        UsedText.Text = $"{Texts.Size(report.Total)} belegt";
        FreeText.Text = report is { WholeVolume: true, Volume: { } volume } ? $"{Texts.Size(volume.Free)} von {Texts.Size(volume.Total)} frei" : "";
        ListTitle.Text = report.WholeVolume ? "Das belegt den Platz" : "Das steckt in diesem Ordner";
        SafeSize.Text = Texts.Size(report.Sum(Safety.Safe));
        CheckSize.Text = Texts.Size(report.Sum(Safety.Check));
        SavingsBox.Visibility = report.Findings.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        var open = (Groups.ItemsSource as IEnumerable<GroupRow>)?.Where(g => g.IsOpen).Select(g => g.Category).ToHashSet() ?? [];
        Groups.ItemsSource = report.Categories.OrderByDescending(c => c.Size).Select((c, index) =>
        {
            var fill = Look.Series(c.Category);
            var top = c.Items.Take(8).ToList();
            var rest = c.Items.Count - top.Count;
            return new GroupRow
            {
                Category = c.Category,
                Title = c.Title,
                Summary = c.Items.Count > 0 ? string.Join(", ", c.Items.Take(3).Select(i => i.Name)) : "Ohne Administratorrechte nicht sichtbar",
                Size = Texts.Size(c.Size),
                Share = Texts.Percent((double)c.Size / total),
                Explanation = c.Category == Category.Hidden && Elevation.IsAdmin
                    ? "Belegter Platz, den Windows keiner Datei zuordnet, etwa die Verwaltung des Dateisystems."
                    : Categories.Explain(c.Category),
                Rest = rest > 0 ? $"und {Texts.Count(rest, "weiterer kleinerer Posten", "weitere kleinere Posten")} mit zusammen {Texts.Size(c.Items.Skip(8).Sum(i => i.Size))}" : "",
                Fill = fill,
                Items = [.. top.Select(i => new ItemRow(i.Name, Texts.Size(i.Size), (double)i.Size / Math.Max(1, top[0].Size), fill, i))],
                AdminButton = c.Category == Category.Hidden && !Elevation.IsAdmin ? Visibility.Visible : Visibility.Collapsed,
                IsOpen = open.Contains(c.Category) || (open.Count == 0 && index == 0),
            };
        }).ToList();
    }

    public void ScrollTo(double offset) => Scroller.ScrollToVerticalOffset(offset);

    private void OnCleanup(object sender, RoutedEventArgs e) => _window.GoCleanup();

    private void OnItem(object sender, RoutedEventArgs e)
    {
        var item = ((ItemRow)((FrameworkElement)sender).DataContext).Item;
        if (item.Folder is { } folder) _window.GoFolder(folder);
        else if (item.File is { } file) _window.GoFolder(file.Folder, file);
    }

    private void OnAdmin(object sender, RoutedEventArgs e)
    {
        if (!_session.IsDemo && Elevation.Restart(_session.Report?.Root.Name)) Application.Current.Shutdown();
    }
}
