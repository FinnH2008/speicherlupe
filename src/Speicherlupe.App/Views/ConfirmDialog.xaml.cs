using System.Windows;
using Speicherlupe.Core;

namespace Speicherlupe.App.Views;

public partial class ConfirmDialog : Window
{
    public ConfirmDialog(IReadOnlyList<(Target Target, Rule? Rule)> what)
    {
        InitializeComponent();
        Question.Text = $"{Texts.Size(what.Sum(w => w.Target.Size))} löschen?";
        var names = what.GroupBy(w => w.Rule?.Title ?? System.IO.Path.GetFileName(w.Target.Path)).Select(g => g.Key).ToList();
        List.Text = string.Join(", ", names.Take(8)) + (names.Count > 8 ? $" und {names.Count - 8} weitere" : "");
    }

    public bool Forever => ForGood.IsChecked == true;
    private void OnYes(object sender, RoutedEventArgs e) => DialogResult = true;
}
