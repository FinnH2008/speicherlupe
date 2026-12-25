using System.Diagnostics;
using System.IO;
using System.Windows.Automation;

// Bedient die fertige App über die Windows-Bedienhilfen und löscht dabei echte Dateien.
// Läuft nur auf einem leeren Laufwerk mit dem Namen PROBE, damit nie etwas Echtes getroffen wird.
// Aufruf: Klickprobe <Speicherlupe.exe> <Laufwerk, z. B. V:\>
var (exe, drive) = (args[0], args[1]);
if (new DriveInfo(drive).VolumeLabel != "PROBE") { Console.Error.WriteLine("Das ist kein Probelaufwerk."); return 2; }

const int MB = 1024 * 1024;
string user = drive + @"Users\Test\", local = user + @"AppData\Local\";
string Put(string path, int days, int megabytes = 20)
{
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    var bytes = new byte[megabytes * MB];
    Random.Shared.NextBytes(bytes);
    File.WriteAllBytes(path, bytes);
    var date = DateTime.UtcNow.AddDays(-days);
    File.SetCreationTimeUtc(path, date);
    File.SetLastWriteTimeUtc(path, date);
    return path;
}

var dump = Put(local + @"CrashDumps\absturz.dmp", 30);
var locked = Put(local + @"CrashDumps\benutzt.dmp", 30);
var tempOld = Put(local + @"Temp\alt.tmp", 5);
var tempNew = Put(local + @"Temp\frisch.tmp", 0);
var downloadOld = Put(user + @"Downloads\alt.zip", 200);
var downloadOld2 = Put(user + @"Downloads\alt-behalten.zip", 200);
var downloadNew = Put(user + @"Downloads\neu.zip", 2);
var video = Put(user + @"Videos\Probe\film.mp4", 10);
Put(user + @"Videos\Probe\Teil 2\film.mp4", 10);
var other = Put(user + @"Videos\Andere\film.mp4", 10, 5);
var windows = Put(drive + @"Windows\System32\wichtig.dll", 100);
var program = Put(drive + @"Program Files\Programm\programm.dll", 100);

var data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Speicherlupe");
var settings = Path.Combine(data, "einstellungen.json");
var ownSettings = File.Exists(settings) ? File.ReadAllText(settings) : null;
var process = Process.Start(new ProcessStartInfo(exe) { ArgumentList = { "--analysiere", drive } })!;
try
{
    const string Dumps = "Absturzberichte auswählen", Temp = "Temporäre Dateien deiner Apps auswählen", Downloads = "Alte Downloads auswählen";
    Go("Platz schaffen");

    Step("Voreinstellung: Unbedenkliches angehakt, der Rest nicht");
    Check(State(Dumps) == ToggleState.On && State(Temp) == ToggleState.On, "Unbedenkliches ist angehakt");
    Check(State(Downloads) == ToggleState.Off, "Alte Downloads sind nicht angehakt");

    Step("Abbrechen löscht nichts");
    Click("Auswahl löschen …");
    Click("Abbrechen");
    Check(File.Exists(dump) && File.Exists(tempOld), "Alle Dateien sind noch da");

    Step("In den Papierkorb, eine Datei wird gerade benutzt");
    using (new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.None))
    {
        Click("Auswahl löschen …");
        Click("Löschen");
        WaitText("in den Papierkorb verschoben");
        WaitText("1 Eintrag wurde übersprungen");
    }
    Check(!File.Exists(dump) && !File.Exists(tempOld), "Absturzbericht und alte Temp-Datei sind weg");
    Check(File.Exists(locked), "Die benutzte Datei blieb liegen");
    Check(File.Exists(tempNew), "Die frische Temp-Datei blieb liegen");
    Check(InBin() == 2, "Beide liegen im Papierkorb");

    Step("Einzelne Datei endgültig löschen");
    foreach (var name in new[] { Dumps, Temp }) if (Find(name, ControlType.CheckBox, 0) is not null && State(name) != ToggleState.Off) Toggle(name);
    Expand("Alte Downloads,");
    Toggle(downloadOld);
    var free = new DriveInfo(drive).TotalFreeSpace;
    Click("Auswahl löschen …");
    Select("Endgültig löschen");
    Click("Löschen");
    WaitText("20 MB gelöscht.");
    Check(!File.Exists(downloadOld), "Der gewählte Download ist weg");
    Check(File.Exists(downloadOld2) && File.Exists(downloadNew), "Die anderen Downloads blieben");
    Check(InBin() == 2, "Er liegt nicht im Papierkorb");
    Check(new DriveInfo(drive).TotalFreeSpace - free > 15 * MB, "Der Platz ist sofort frei");

    Step("Ganzen Ordner über die Ordneransicht löschen");
    Go("Warum voll?");
    if (Find("Videos › Probe,", ControlType.Button, 0) is null) Expand("Fotos, Videos, Musik,");
    Click("Videos › Probe,");
    Click("Löschen …");
    Click("Löschen");
    WaitText("in den Papierkorb verschoben");
    Check(!Directory.Exists(Path.GetDirectoryName(video)), "Der Ordner ist weg");
    Check(File.Exists(other), "Der Nachbarordner blieb");

    Step("Windows und Programme sind gesperrt");
    foreach (var item in new[] { "Windows-Systemdateien,", "Programm," })
    {
        Go("Warum voll?");
        if (Find(item, ControlType.Button, 0) is null) Expand(item[0] == 'W' ? "Windows," : "Programme,");
        Click(item);
        Find("Im Explorer zeigen", ControlType.Button);
        Check(Find("Löschen …", ControlType.Button, 1) is null, $"Kein Löschknopf bei „{item.TrimEnd(',')}“");
    }

    Step("Papierkorb leeren");
    Go("Platz schaffen");
    Expand("Papierkorb,");
    free = new DriveInfo(drive).TotalFreeSpace;
    Click("Papierkorb leeren …");
    Click("OK");
    WaitText("Der Papierkorb ist leer.");
    Check(InBin() == 0, "Der Papierkorb ist leer");
    Check(new DriveInfo(drive).TotalFreeSpace - free > 60 * MB, "Der Platz ist frei");

    Step("Zum Schluss");
    foreach (var file in new[] { locked, tempNew, downloadOld2, downloadNew, other, windows, program }) Check(File.Exists(file), "Noch da: " + file);
    Check(!process.HasExited, "Die App läuft noch");
    var log = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Speicherlupe\fehler.log");
    Check(!File.Exists(log), "Die App hat keinen Fehler gemeldet");

    Step("Neuigkeiten nach einem Update, und nur einmal");
    void Restart(string? seen)
    {
        if (!process.HasExited) process.Kill();
        process.WaitForExit();
        Directory.CreateDirectory(data);
        if (seen is not null) File.WriteAllText(settings, $"{{\"LastSeenVersion\":\"{seen}\"}}");
        process = Process.Start(new ProcessStartInfo(exe))!;
        Find("Einstellungen", ControlType.RadioButton);
    }
    Restart("1.0.0");
    WaitText("Neu in Version ");
    Click("Alles klar");
    Restart(null);
    Thread.Sleep(3000);
    Check(Find("Alles klar", ControlType.Button, 1) is null, "Beim nächsten Start erscheint nichts mehr");
    Go("Einstellungen");
    Click("Was ist neu?");
    WaitText("Neu in Version ");
    Click("Alles klar");
    Check(!process.HasExited && !File.Exists(log), "Die App läuft ohne Fehler weiter");
    Console.WriteLine("Die Klickprobe ist bestanden.");
    return 0;
}
catch (Exception e)
{
    Console.Error.WriteLine($"FEHLER ({e.GetType().Name}): {e.Message}");
    foreach (var window in Windows())
        foreach (AutomationElement at in window.FindAll(TreeScope.Subtree, Condition.TrueCondition))
            try { if (at.Current.Name.Length > 0) Console.Error.WriteLine($"  {at.Current.ControlType.ProgrammaticName}: {at.Current.Name}"); }
            catch (ElementNotAvailableException) { }
    return 1;
}
finally
{
    if (!process.HasExited) process.Kill();
    process.WaitForExit();
    if (ownSettings is not null) File.WriteAllText(settings, ownSettings); else if (File.Exists(settings)) File.Delete(settings);
}

static void Step(string text) => Console.WriteLine("\n" + text);
static void Check(bool good, string text)
{
    if (!good) throw new InvalidOperationException("Stimmt nicht: " + text);
    Console.WriteLine("  ok: " + text);
}

int InBin() => Directory.Exists(drive + "$Recycle.Bin")
    ? Directory.EnumerateFiles(drive + "$Recycle.Bin", "$R*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 }).Count() : 0;

IEnumerable<AutomationElement> Windows() =>
    AutomationElement.RootElement.FindAll(TreeScope.Children, new PropertyCondition(AutomationElement.ProcessIdProperty, process.Id)).Cast<AutomationElement>();

// Während Fenster auf- und zugehen, scheitert das Ablesen manchmal kurz. Dann wird bis zum Zeitlimit neu hingesehen.
static bool IsPassing(Exception e) => e is ElementNotAvailableException or InvalidOperationException
    or System.ComponentModel.Win32Exception or System.Runtime.InteropServices.COMException or UnauthorizedAccessException;

// Endet der Name mit einem Komma, reicht der Anfang: dahinter steht die Größe.
AutomationElement? Find(string name, ControlType type, int seconds = 60)
{
    var watch = Stopwatch.StartNew();
    do
    {
        try
        {
            foreach (var window in Windows())
                foreach (AutomationElement at in window.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, type)))
                    if (name.EndsWith(',') ? at.Current.Name.StartsWith(name, StringComparison.Ordinal) : at.Current.Name == name) return at;
        }
        catch (Exception e) when (IsPassing(e)) { }
        if (seconds > 0) Thread.Sleep(250);
    } while (watch.Elapsed.TotalSeconds < seconds);
    return seconds > 1 ? throw new InvalidOperationException($"„{name}“ ({type.ProgrammaticName}) ist nicht da.") : null;
}

void Click(string name)
{
    var button = Find(name, ControlType.Button)!;
    for (var i = 0; i < 40 && !button.Current.IsEnabled; i++) Thread.Sleep(250);
    ((InvokePattern)button.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
    Thread.Sleep(400);
}

void Go(string name) { Select(name); }
void Select(string name)
{
    ((SelectionItemPattern)Find(name, ControlType.RadioButton)!.GetCurrentPattern(SelectionItemPattern.Pattern)).Select();
    Thread.Sleep(400);
}

TogglePattern Box(string name) => (TogglePattern)Find(name, ControlType.CheckBox)!.GetCurrentPattern(TogglePattern.Pattern);
ToggleState State(string name) => Box(name).Current.ToggleState;
void Toggle(string name) { Box(name).Toggle(); Thread.Sleep(200); }

void Expand(string name)
{
    var row = (TogglePattern)Find(name, ControlType.Button)!.GetCurrentPattern(TogglePattern.Pattern);
    if (row.Current.ToggleState != ToggleState.On) row.Toggle();
    Thread.Sleep(400);
}

void WaitText(string part)
{
    var watch = Stopwatch.StartNew();
    while (watch.Elapsed.TotalSeconds < 60)
    {
        try
        {
            foreach (var window in Windows())
                foreach (AutomationElement at in window.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text)))
                    if (at.Current.Name.Contains(part, StringComparison.Ordinal)) { Console.WriteLine("  App sagt: " + at.Current.Name); return; }
        }
        catch (Exception e) when (IsPassing(e)) { }
        Thread.Sleep(250);
    }
    throw new InvalidOperationException($"Der Text „{part}“ erscheint nicht.");
}
