using System.IO;
using System.Windows;
using System.Windows.Threading;
using Speicherlupe.Core;

namespace Speicherlupe.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnProblem;
        Settings.Load();
        Look.Apply(Settings.Current.Theme);
        Microsoft.Win32.SystemEvents.UserPreferenceChanged += (_, _) => Dispatcher.BeginInvoke(Look.FollowSystem);
        if (Elevation.IsAdmin) Elevation.AllowReadingEverything();

        string? After(string name)
        {
            var at = Array.IndexOf(e.Args, name);
            return at >= 0 && at + 1 < e.Args.Length ? e.Args[at + 1] : null;
        }

        var pictures = After("--bilder");
        var session = new Session(isDemo: pictures is not null || e.Args.Contains("--demo"));
        var window = new MainWindow(session);
        MainWindow = window;
        window.Show();
        if (pictures is not null) _ = Pictures.TakeAsync(window, session, pictures);
        else if (session.IsDemo) session.UseDemo();
        else if (After("--analysiere") is { } path && Directory.Exists(path)) _ = session.ScanAsync(path);
        else _ = Dispatcher.BeginInvoke(() => Views.NewsDialog.ShowAfterUpdate(window), DispatcherPriority.ApplicationIdle);
    }

    private void OnProblem(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(Settings.Folder);
            File.AppendAllText(Path.Combine(Settings.Folder, "fehler.log"), $"{DateTime.Now:s} {e.Exception}\n\n");
        }
        catch (IOException) { }
        if (Environment.GetCommandLineArgs().Contains("--bilder")) { Environment.Exit(3); return; }
        MessageBox.Show("Da ist etwas schiefgegangen: " + e.Exception.Message + "\n\nEinzelheiten stehen in " + Path.Combine(Settings.Folder, "fehler.log"),
            "Speicherlupe", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
