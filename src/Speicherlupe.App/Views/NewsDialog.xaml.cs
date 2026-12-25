using System.Windows;
using Speicherlupe.Core;

namespace Speicherlupe.App.Views;

public partial class NewsDialog : Window
{
    public NewsDialog(IReadOnlyList<NewsEntry> entries)
    {
        InitializeComponent();
        Entries.ItemsSource = entries;
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();

    /// <summary>Zeigt nach einem Update einmal, was neu ist. Wer die App frisch installiert, sieht nichts.</summary>
    public static void ShowAfterUpdate(Window owner)
    {
        var current = new Version(Session.Version.ToString(3));
        var settings = Settings.Current;
        var known = Version.TryParse(settings.LastSeenVersion, out var seen);
        if (known && seen >= current) return;
        var news = known || Settings.UsedBefore ? News.Since(seen, current) : [];
        settings.LastSeenVersion = current.ToString();
        settings.Save();
        if (news.Count > 0) new NewsDialog(news) { Owner = owner }.ShowDialog();
    }
}
