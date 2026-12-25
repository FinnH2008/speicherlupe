using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using Speicherlupe.Core;

namespace Speicherlupe.App.Views;

public sealed class TargetRow(Target target, bool canSelect) : Notifier
{
    private bool _isChecked;
    public Target Target { get; } = target;
    public string Path { get; } = target.Path;
    public string Size { get; } = Texts.Size(target.Size);
    public string Age { get; } = Texts.Age(target.Modified, DateTime.UtcNow);
    public override string ToString() => Path;
    public string ShowLabel => "Im Explorer zeigen: " + Path;
    public Visibility CanSelect { get; } = canSelect ? Visibility.Visible : Visibility.Collapsed;
    public bool IsChecked { get => _isChecked; set => Set(ref _isChecked, value); }
}

public sealed class FindingRow : Notifier
{
    private const int Shown = 40;
    private bool _isOpen;

    public FindingRow(Finding finding)
    {
        Finding = finding;
        var rule = finding.Rule;
        Selectable = rule.Action == ActionKind.Delete && (!rule.NeedsAdmin || Elevation.IsAdmin);
        AllTargets = [.. finding.Targets.Select(t => new TargetRow(t, Selectable && finding.Targets.Count > 1))];
        // Mehr als vierzig Zeilen liest niemand. Alles Weitere bleibt über das Häkchen oben wählbar.
        Targets = [.. AllTargets.Take(Shown)];
        foreach (var target in AllTargets) target.PropertyChanged += (_, _) => Ticked();
    }

    /// <summary>Ein Häkchen hat sich geändert, egal ob mit Maus, Tastatur oder Bedienhilfe.</summary>
    public event Action? SelectionChanged;
    private bool _many;

    private void Ticked()
    {
        if (_many) return;
        Tell(nameof(Checked));
        SelectionChanged?.Invoke();
    }

    public Finding Finding { get; }
    public Rule Rule => Finding.Rule;
    public bool Selectable { get; }
    public IReadOnlyList<TargetRow> AllTargets { get; }
    public IReadOnlyList<TargetRow> Targets { get; }
    public string Title => Rule.Title;
    public string What => Rule.What;
    public string Consequence => Rule.Consequence + (Rule.NeedsAdmin && !Elevation.IsAdmin && Rule.Action == ActionKind.Delete ? " Zum Löschen musst du die Speicherlupe als Administrator starten." : "");
    public string Size => Texts.Size(Finding.Size);
    public string Rest => AllTargets.Count > Shown ? $"und {Texts.Count(AllTargets.Count - Shown, "weiterer Ort", "weitere Orte")}. Das Häkchen ganz oben wählt sie mit aus." : "";
    public string Spoken => $"{Title}, {Size}";
    public override string ToString() => Spoken;
    public string CheckLabel => Title + " auswählen";
    public Visibility CanSelect => Selectable ? Visibility.Visible : Visibility.Collapsed;
    public Visibility CannotSelect => Selectable ? Visibility.Collapsed : Visibility.Visible;
    public string? ToolLabel => Rule.Action == ActionKind.EmptyBin ? "Papierkorb leeren …" : Rule.ToolLabel;
    public Visibility HasTool => ToolLabel is null ? Visibility.Collapsed : Visibility.Visible;
    public bool IsOpen { get => _isOpen; set { if (Set(ref _isOpen, value)) Tell(nameof(Arrow)); } }
    public string Arrow => IsOpen ? "\uE70E" : "\uE70D";

    public bool? Checked
    {
        get => AllTargets.All(t => t.IsChecked) ? true : AllTargets.Any(t => t.IsChecked) ? null : false;
        set
        {
            _many = true;
            foreach (var target in AllTargets) target.IsChecked = value == true;
            _many = false;
            Ticked();
        }
    }
}

public partial class CleanupView : UserControl
{
    private readonly Session _session;
    private List<FindingRow> _rows = [];
    private DirNode? _root;

    public CleanupView(Session session)
    {
        InitializeComponent();
        _session = session;
    }

    public void Fill(DiskReport report)
    {
        // Nach dem Löschen oder einem Farbwechsel bleibt die Auswahl, wie sie war.
        var again = _root == report.Root;
        var open = _rows.Where(r => r.IsOpen).Select(r => r.Rule).ToHashSet();
        var ticked = _rows.SelectMany(r => r.AllTargets).Where(t => t.IsChecked).Select(t => t.Path).ToHashSet();
        if (!again) ResultBox.Visibility = Visibility.Collapsed;
        _root = report.Root;
        _rows = [.. report.Findings.Select(f => new FindingRow(f))];
        foreach (var row in _rows.Where(r => r.Selectable))
        {
            row.IsOpen = again && open.Contains(row.Rule);
            foreach (var target in row.AllTargets) target.IsChecked = again ? ticked.Contains(target.Path) : row.Rule.Safety == Safety.Safe;
        }
        foreach (var row in _rows) row.SelectionChanged += Count;
        var safe = _rows.Where(r => r.Rule.Safety == Safety.Safe).ToList();
        var check = _rows.Where(r => r.Rule.Safety == Safety.Check).ToList();
        SafeList.ItemsSource = safe;
        CheckList.ItemsSource = check;
        SafeSum.Text = Texts.Size(report.Sum(Safety.Safe));
        CheckSum.Text = Texts.Size(report.Sum(Safety.Check));
        SafeBox.Visibility = safe.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        CheckBoxes.Visibility = check.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        Nothing.Visibility = _rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Count();
    }

    public void Reveal(Finding finding)
    {
        foreach (var row in _rows) if (row.Finding == finding) row.IsOpen = true;
    }

    public void OpenForPicture(string id)
    {
        foreach (var row in _rows) row.IsOpen = row.Rule.Id == id;
        UpdateLayout();
        var at = _rows.FindIndex(r => r.IsOpen);
        var list = at < SafeList.Items.Count ? SafeList : CheckList;
        ((FrameworkElement)list.ItemContainerGenerator.ContainerFromIndex(at < SafeList.Items.Count ? at : at - SafeList.Items.Count)).BringIntoView();
    }

    private List<(Target Target, Rule? Rule)> Selection() =>
        [.. _rows.SelectMany(r => r.AllTargets.Where(t => t.IsChecked).Select(t => (t.Target, (Rule?)r.Rule)))];

    private void Count()
    {
        var selection = Selection();
        Sum.Text = selection.Count == 0 ? "Noch nichts ausgewählt" : $"Ausgewählt: {Texts.Size(selection.Sum(s => s.Target.Size))}";
        DeleteButton.IsEnabled = selection.Count > 0;
    }

    private void OnShow(object sender, RoutedEventArgs e) => Shell.Show(((TargetRow)((FrameworkElement)sender).DataContext).Path);

    private async void OnTool(object sender, RoutedEventArgs e)
    {
        var row = (FindingRow)((FrameworkElement)sender).DataContext;
        if (row.Rule.Action != ActionKind.EmptyBin) { Shell.OpenTool(row.Rule.Tool!); return; }
        var window = Window.GetWindow(this)!;
        if (MessageBox.Show(window, $"Papierkorb auf diesem Laufwerk leeren? {row.Size} werden endgültig gelöscht.", "Papierkorb leeren",
            MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel) != MessageBoxResult.OK) return;
        var done = await _session.EmptyBinAsync(new WindowInteropHelper(window).Handle);
        Say(done ? "Der Papierkorb ist leer." : "Der Papierkorb ließ sich nicht leeren.");
    }

    private async void OnDelete(object sender, RoutedEventArgs e)
    {
        var selection = Selection();
        var window = Window.GetWindow(this)!;
        var dialog = new ConfirmDialog(selection) { Owner = window };
        if (dialog.ShowDialog() != true) return;
        var result = await _session.CleanAsync(selection, dialog.Forever, new WindowInteropHelper(window).Handle);
        if (result is not null) Say(Describe(result, dialog.Forever));
    }

    public static string Describe(CleanResult result, bool forever)
    {
        if (result is { Removed: 0, Problem: { } only }) return "Nichts gelöscht. " + only;
        var text = result.Removed == 0 ? "Es wurde nichts gelöscht."
            : forever ? $"{Texts.Size(result.Bytes)} gelöscht."
            : $"{Texts.Size(result.Bytes)} in den Papierkorb verschoben. Der Platz wird frei, sobald du ihn leerst.";
        if (result.Cancelled) text += " Du hast den Vorgang abgebrochen.";
        else if (result.Skipped > 0) text += $" {Texts.Count(result.Skipped, "Eintrag wurde", "Einträge wurden")} übersprungen, meist weil ein Programm ihn gerade benutzt.".Replace("Programm ihn", result.Skipped == 1 ? "Programm ihn" : "Programm sie");
        return text;
    }

    private void Say(string text)
    {
        Result.Text = text;
        ResultBox.Visibility = Visibility.Visible;
        Scroller.ScrollToTop();
    }
}
