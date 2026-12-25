using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using Speicherlupe.Core;

namespace Speicherlupe.App;

public enum ThemeChoice { System, Light, Dark }

/// <summary>Farben für hell und dunkel. Die Reihenfolge der Kategorien ist auf Farbsehschwächen geprüft.</summary>
public static class Look
{
    private static readonly string[] SeriesLight = ["#257de0", "#f47230", "#00b894", "#f2a600", "#ee7fac", "#008a17", "#6a4ce2", "#ec4647", "#8b8a84", "#c4c2bb"];
    private static readonly string[] SeriesDark = ["#338ced", "#e76624", "#00a888", "#d28e05", "#e24d8b", "#0aac23", "#9887ef", "#eb6263", "#8f8e88", "#55544f"];

    public static bool IsDark { get; private set; }
    public static event Action? Changed;

    public static void Apply(ThemeChoice choice)
    {
        var app = Application.Current;
        IsDark = choice == ThemeChoice.Dark || (choice == ThemeChoice.System && SystemIsDark());
        app.ThemeMode = choice switch { ThemeChoice.Light => ThemeMode.Light, ThemeChoice.Dark => ThemeMode.Dark, _ => ThemeMode.System };
        void Set(string key, string light, string dark) => app.Resources[key] = Brush(IsDark ? dark : light);
        Set("Paper", "#fbfaf7", "#191919");
        Set("Side", "#f1efe9", "#121212");
        Set("Raised", "#ffffff", "#232322");
        Set("Ink", "#1d2430", "#efeee9");
        Set("InkSoft", "#5d6068", "#a5a49e");
        Set("Line", "#dfdcd3", "#383734");
        Set("Track", "#e6e3da", "#33322f");
        Set("Hover", "#0f1d2430", "#12ffffff");
        Set("Selected", "#1c1d2430", "#20ffffff");
        Set("Magnitude", "#257de0", "#338ced");
        Set("Good", "#006c10", "#4cc95e");
        Set("Warn", "#8a5a00", "#fbb315");
        Set("Stop", "#b3282a", "#f28384");
        Changed?.Invoke();
    }

    public static void FollowSystem()
    {
        if (Settings.Current.Theme == ThemeChoice.System && IsDark != SystemIsDark()) Apply(ThemeChoice.System);
    }

    public static SolidColorBrush Series(Category category) => Brush((IsDark ? SeriesDark : SeriesLight)[(int)category]);

    public static SolidColorBrush Brush(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }

    private static bool SystemIsDark() =>
        Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 0;
}
