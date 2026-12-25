using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using Speicherlupe.Core;

namespace Speicherlupe.App.Views;

/// <summary>Erklärt rechts, was gerade ausgewählt ist.</summary>
public partial class DetailPanel : UserControl
{
    private Session? _session;
    private Target? _target;
    private Rule? _rule;

    public DetailPanel() => InitializeComponent();
    public void Use(Session session) => _session = session;
    public void Say(string text) => Result.Text = text;

    public void Show(DirNode? folder, FileEntry? file)
    {
        Result.Text = "";
        _target = new(file is null ? folder : null, file);
        var about = file is not null ? Analyzer.Explain(file) : Analyzer.Explain(folder!);
        _rule = about.Rule;
        Title.Text = about.Title;
        Size.Text = Texts.Size(_target.Size);
        var age = "zuletzt geändert " + Texts.Age(_target.Modified, DateTime.UtcNow);
        Facts.Text = file is not null
            ? $"{FileKinds.Label(file.Kind)}, {age}" + (file.Length > file.Size * 11 / 10 ? $". Eigentlich {Texts.Size(file.Length)} groß, aber komprimiert oder nur zum Teil hier." : "")
            : folder!.Problem == ScanProblem.Denied ? "Ohne Administratorrechte nicht lesbar" : $"{Texts.Count(folder.FileCount, "Datei", "Dateien")}, {age}";
        Mark.Safety = about.Safety;
        Mark.Visibility = file is null && folder!.Parent is null ? Visibility.Collapsed : Visibility.Visible;
        What.Text = about.What;
        Consequence.Text = about.Consequence;
        Place.Text = _target.Path;
        var tool = _rule is { Action: ActionKind.OpenTool } ? _rule.ToolLabel : null;
        Tool.Content = tool;
        Tool.Visibility = tool is null ? Visibility.Collapsed : Visibility.Visible;

        // Was die Wissensdatenbank schützt, bleibt auch dann gesperrt, wenn der Pfad an sich erlaubt wäre.
        var keep = about.Safety == Safety.Keep || _rule is { Suggest: true, Action: not ActionKind.Delete } || folder is { Parent: null } && file is null;
        var reason = keep ? "Löschen ist hier gesperrt." : Protector.WhyNot(_target.Path);
        if (_rule is { Action: ActionKind.Delete, NeedsSibling: null } && _target.Folder?.Rule == _rule) reason = "Diesen Ordner leerst du unter „Platz schaffen“.";
        Delete.Visibility = reason is null ? Visibility.Visible : Visibility.Collapsed;
        Locked.Text = reason ?? "";
    }

    private void OnTool(object sender, RoutedEventArgs e) => Shell.OpenTool(_rule!.Tool!);
    private void OnShow(object sender, RoutedEventArgs e) => Shell.Show(_target!.Path);

    private async void OnDelete(object sender, RoutedEventArgs e)
    {
        if (_target is not { } target || _session is null) return;
        var window = Window.GetWindow(this)!;
        // Ohne Regel, damit genau das Ausgewählte verschwindet und nicht nur ein Inhalt.
        List<(Target, Rule?)> what = [(target, null)];
        var dialog = new ConfirmDialog(what) { Owner = window };
        if (dialog.ShowDialog() != true) return;
        var result = await _session.CleanAsync(what, dialog.Forever, new WindowInteropHelper(window).Handle);
        if (result is not null) Say(CleanupView.Describe(result, dialog.Forever));
    }
}
