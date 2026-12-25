using System.Windows;
using System.Windows.Controls;

namespace Speicherlupe.App.Views;

public partial class SettingsView : UserControl
{
    private readonly UpdateService _updates;

    public SettingsView(UpdateService updates)
    {
        InitializeComponent();
        _updates = updates;
        DataContext = updates;
        ThemeSystem.IsChecked = Settings.Current.Theme == ThemeChoice.System;
        ThemeLight.IsChecked = Settings.Current.Theme == ThemeChoice.Light;
        ThemeDark.IsChecked = Settings.Current.Theme == ThemeChoice.Dark;
        Automatic.IsChecked = Settings.Current.AutomaticUpdates;
        ThemeSystem.Checked += OnTheme;
        ThemeLight.Checked += OnTheme;
        ThemeDark.Checked += OnTheme;
        Automatic.Checked += OnAutomatic;
        Automatic.Unchecked += OnAutomatic;
        About.Text = $"Speicherlupe {Session.Version.ToString(3)}";
    }

    private void OnTheme(object sender, RoutedEventArgs e)
    {
        Settings.Current.Theme = sender == ThemeLight ? ThemeChoice.Light : sender == ThemeDark ? ThemeChoice.Dark : ThemeChoice.System;
        Settings.Current.Save();
        Look.Apply(Settings.Current.Theme);
    }

    private void OnAutomatic(object sender, RoutedEventArgs e)
    {
        Settings.Current.AutomaticUpdates = Automatic.IsChecked == true;
        Settings.Current.Save();
    }

    private void OnNews(object sender, RoutedEventArgs e) =>
        new NewsDialog(Core.News.All) { Owner = Window.GetWindow(this) }.ShowDialog();

    private void OnLook(object sender, RoutedEventArgs e) => _ = _updates.LookAsync();
}
