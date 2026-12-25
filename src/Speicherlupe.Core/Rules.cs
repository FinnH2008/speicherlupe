namespace Speicherlupe.Core;

/// <summary>Was die Speicherlupe über einen Ordner oder eine Datei weiß.</summary>
public sealed record Rule(string Id, string Title, Safety Safety, string What, string Consequence)
{
    /// <summary>
    /// Pfade ab dem Laufwerk. „*“ steht für genau einen Ordner, „Name*“ für einen Anfang.
    /// Beginnt ein Pfad mit „**\“, darf er überall unter eigenen Dateien liegen.
    /// </summary>
    public string[] Folders { get; init; } = [];
    public string[] FilePaths { get; init; } = [];
    /// <summary>Ohne Angabe entscheidet weiter die Dateiart.</summary>
    public Category? Category { get; init; }
    /// <summary>Jeder Unterordner ist ein eigener Posten, etwa ein Programm oder ein Spiel.</summary>
    public bool EachChild { get; init; }
    /// <summary>Als Möglichkeit zum Platzsparen vorschlagen.</summary>
    public bool Suggest { get; init; }
    public ActionKind Action { get; init; }
    /// <summary>Programm oder Adresse für <see cref="ActionKind.OpenTool"/>.</summary>
    public string? Tool { get; init; }
    public string? ToolLabel { get; init; }
    /// <summary>Beim Leeren bleiben jüngere Dateien liegen.</summary>
    public TimeSpan KeepNewerThan { get; init; }
    /// <summary>Diese Datei muss daneben liegen, sonst ist es etwas anderes.</summary>
    public string? NeedsSibling { get; init; }
    public bool NeedsAdmin { get; init; }
}

public static class KnowledgeBase
{
    private const string Storage = "ms-settings:storagesense", StorageLabel = "Windows-Speicherverwaltung öffnen";
    private const string Apps = "ms-settings:appsfeatures", AppsLabel = "Installierte Apps öffnen";
    private const string User = @"Users\*\", Local = @"Users\*\AppData\Local\", Roaming = @"Users\*\AppData\Roaming\";

    private static Rule Cache(string id, string title, string what, string consequence, params string[] folders) =>
        new(id, title, Safety.Safe, what, consequence)
        { Folders = folders, Category = Category.Cache, Suggest = true, Action = ActionKind.Delete };

    private static string[] Chromium(string data, bool profiles = true)
    {
        string[] names = ["Cache", "Code Cache", "GPUCache", "DawnGraphiteCache", "DawnWebGPUCache"];
        var inside = names.Select(n => data + (profiles ? @"\*\" : @"\") + n);
        return [.. inside, data + @"\ShaderCache", data + @"\GrShaderCache"];
    }

    private static Rule Browser(string id, string name, params string[] folders) => Cache("browser-" + id, $"Zwischenspeicher von {name}",
        $"{name} hebt Bilder und Teile besuchter Webseiten auf, damit sie beim nächsten Besuch schneller laden.",
        "Webseiten laden beim ersten Besuch etwas langsamer. Lesezeichen, Passwörter und Anmeldungen bleiben. Schließe den Browser vorher.",
        folders);

    private static Rule Describe(string id, string title, string what, string consequence, params string[] folders) =>
        new(id, title, Safety.Keep, what, consequence) { Folders = folders };

    /// <summary>Für Cache-Ordner in App-Daten, zu denen es keine eigene Regel gibt.</summary>
    public static readonly Rule ProbablyCache = new("cache-other", "Vermutlich Cache anderer Apps", Safety.Check,
        "Diese Ordner heißen so, wie Apps ihre Zwischenspeicher nennen. Die Speicherlupe kennt die Apps aber nicht genau genug, um es zu versprechen.",
        "Meist legt die App den Ordner einfach neu an. Schau vorher nach, zu welcher App er gehört, und beende sie.")
    { Category = Category.Cache, Suggest = true, Action = ActionKind.Delete };

    public static readonly IReadOnlySet<string> CacheNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    { "Cache", "Caches", "Code Cache", "GPUCache", "CachedData", "ShaderCache", "DawnCache", "HTTPCache", "WebCache" };

    public static readonly IReadOnlyList<Rule> All =
    [
        // Unbedenklich
        Cache("temp-user", "Temporäre Dateien deiner Apps",
            "Hier legen Programme Dateien ab, die sie nur kurz brauchen, zum Beispiel beim Installieren. Viele räumen danach nicht auf.",
            "Nichts Spürbares. Was jünger als ein Tag oder gerade in Benutzung ist, bleibt liegen.",
            Local + "Temp") with { KeepNewerThan = TimeSpan.FromDays(1) },
        Cache("temp-windows", "Temporäre Dateien von Windows",
            "Der gemeinsame Ablageplatz für kurzlebige Dateien von Windows und Installationsprogrammen.",
            "Nichts Spürbares. Was jünger als ein Tag oder gerade in Benutzung ist, bleibt liegen.",
            @"Windows\Temp") with { KeepNewerThan = TimeSpan.FromDays(1), NeedsAdmin = true },
        Browser("chrome", "Chrome", Chromium(Local + @"Google\Chrome\User Data")),
        Browser("edge", "Edge", Chromium(Local + @"Microsoft\Edge\User Data")),
        Browser("brave", "Brave", Chromium(Local + @"BraveSoftware\Brave-Browser\User Data")),
        Browser("vivaldi", "Vivaldi", Chromium(Local + @"Vivaldi\User Data")),
        Browser("opera", "Opera", [Local + @"Opera Software\*\Cache", Local + @"Opera Software\*\*\Cache"]),
        Browser("firefox", "Firefox", Local + @"Mozilla\Firefox\Profiles\*\cache2", Local + @"Mozilla\Firefox\Profiles\*\startupCache"),
        Cache("inetcache", "Internet-Zwischenspeicher von Windows",
            "Teile von Webseiten, die Windows und ältere Programme zwischengespeichert haben.",
            "Einzelne Inhalte werden beim nächsten Mal neu geladen.",
            Local + @"Microsoft\Windows\INetCache"),
        Cache("shader", "Shader-Cache der Grafikkarte",
            "Fertig umgerechnete Grafikeffekte von Spielen und Programmen.",
            "Spiele starten beim ersten Mal etwas langsamer oder ruckeln kurz. Danach ist alles wie vorher.",
            Local + "D3DSCache", Local + @"NVIDIA\DXCache", Local + @"NVIDIA\GLCache", @"Users\*\AppData\LocalLow\NVIDIA\PerDriverVersion\DXCache",
            Local + @"AMD\DxCache", Local + @"AMD\DxcCache", Local + @"AMD\VkCache"),
        Cache("steam-shader", "Shader-Cache von Steam",
            "Fertig umgerechnete Grafikeffekte, die Steam zu deinen Spielen sammelt.",
            "Steam lädt oder berechnet sie beim nächsten Spielstart neu. Spielstände sind nicht betroffen.",
            @"**\steamapps\shadercache", @"Program Files (x86)\Steam\steamapps\shadercache", @"Program Files\Steam\steamapps\shadercache"),
        Cache("crash", "Absturzberichte",
            "Speicherabbilder und Berichte von abgestürzten Programmen. Sie helfen nur Entwicklern bei der Fehlersuche.",
            "Nichts Spürbares, außer du willst einen Absturz gerade untersuchen lassen.",
            Local + "CrashDumps", Local + @"Microsoft\Windows\WER\ReportArchive", Local + @"Microsoft\Windows\WER\ReportQueue"),
        Cache("crash-windows", "Absturzberichte von Windows",
            "Speicherabbilder nach einem Bluescreen und gesammelte Fehlerberichte.",
            "Nichts Spürbares, außer du willst einen Absturz gerade untersuchen lassen.",
            @"Windows\Minidump", @"Windows\LiveKernelReports", @"ProgramData\Microsoft\Windows\WER\ReportArchive", @"ProgramData\Microsoft\Windows\WER\ReportQueue")
            with { FilePaths = [@"Windows\MEMORY.DMP"], NeedsAdmin = true },
        Cache("discord", "Zwischenspeicher von Discord",
            "Bilder, Videos und Oberfläche, die Discord schon einmal geladen hat.",
            "Discord lädt sie bei Bedarf neu. Deine Nachrichten liegen nicht hier. Beende Discord vorher.",
            Chromium(Roaming + "discord", profiles: false)),
        Cache("teams", "Zwischenspeicher von Teams",
            "Bilder und Oberfläche, die Teams schon einmal geladen hat.",
            "Teams startet einmal langsamer. Chats und Dateien liegen online. Beende Teams vorher.",
            Chromium(Local + @"Packages\MSTeams_*\LocalCache\Microsoft\MSTeams\EBWebView")),
        Cache("vscode", "Zwischenspeicher von Visual Studio Code",
            "Vorbereitete Programmteile und heruntergeladene Erweiterungspakete.",
            "Der nächste Start dauert länger. Einstellungen und Erweiterungen bleiben. Beende VS Code vorher.",
            [.. Chromium(Roaming + "Code", profiles: false), Roaming + @"Code\CachedData", Roaming + @"Code\CachedExtensionVSIXs"]),
        Cache("adobe-media", "Medien-Cache von Adobe",
            "Vorschaudateien, die Premiere Pro und After Effects zu deinen Videos anlegen.",
            "Beim Öffnen eines Projekts werden sie neu berechnet, das kann dauern. Projekte und Videos bleiben.",
            Roaming + @"Adobe\Common\Media Cache Files", Roaming + @"Adobe\Common\Media Cache"),
        Cache("npm", "Paket-Cache von npm und Yarn",
            "Kopien heruntergeladener Pakete für die Softwareentwicklung.",
            "Pakete werden bei der nächsten Installation wieder heruntergeladen. Projekte bleiben unverändert.",
            Local + "npm-cache", Local + @"Yarn\Cache"),
        Cache("pip", "Paket-Cache von Python",
            "Kopien heruntergeladener Python-Pakete.",
            "Pakete werden bei der nächsten Installation wieder heruntergeladen. Installierte Pakete bleiben.",
            Local + @"pip\Cache", Local + @"uv\cache"),

        // Windows erledigt es sicher
        new("windows-update", "Heruntergeladene Windows-Updates", Safety.Safe,
            "Update-Pakete, die Windows geladen hat. Nach dem Installieren werden sie nicht mehr gebraucht.",
            "Noch nicht installierte Updates lädt Windows neu. In der Speicherverwaltung unter „Temporäre Dateien“ auswählen.")
        { Folders = [@"Windows\SoftwareDistribution\Download"], Category = Category.Cache, Suggest = true, Action = ActionKind.OpenTool, Tool = Storage, ToolLabel = StorageLabel },
        new("delivery", "Übermittlungsoptimierung", Safety.Safe,
            "Update-Teile, die Windows aufhebt, um sie an andere PCs weiterzugeben.",
            "Nichts Spürbares. In der Speicherverwaltung unter „Temporäre Dateien“ auswählen.")
        { Folders = [@"Windows\ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization"], Category = Category.Cache, Suggest = true, Action = ActionKind.OpenTool, Tool = Storage, ToolLabel = StorageLabel },

        // Erst prüfen
        new("recycle-bin", "Papierkorb", Safety.Check,
            "Alles, was du gelöscht hast. Es belegt weiter Platz, bis du den Papierkorb leerst.",
            "Die Dateien sind danach endgültig weg. Wirf vorher einen Blick hinein.")
        { Folders = ["$Recycle.Bin", "RECYCLER"], Category = Category.Leftovers, Suggest = true, Action = ActionKind.EmptyBin },
        new("windows-old", "Vorherige Windows-Version", Safety.Check,
            "Nach einem großen Update hebt Windows die alte Version auf, damit du zurückwechseln kannst. Meist löscht es sie nach zehn Tagen selbst.",
            "Du kannst nicht mehr zur alten Version zurück. Nach einer Neuinstallation können darin noch alte eigene Dateien unter „Users“ liegen, sieh vorher nach. In der Speicherverwaltung unter „Temporäre Dateien“ auswählen.")
        { Folders = ["Windows.old", "$WINDOWS.~BT", "$Windows.~WS"], Category = Category.Leftovers, Suggest = true, Action = ActionKind.OpenTool, Tool = Storage, ToolLabel = StorageLabel },
        new("restore", "Wiederherstellungspunkte", Safety.Check,
            "Sicherungen der Systemeinstellungen, mit denen Windows nach einem Problem auf einen früheren Stand zurückkann.",
            "Du verlierst die Möglichkeit zurückzugehen. Unter „Konfigurieren“ lässt sich auch nur der maximale Platz begrenzen.")
        { Folders = ["System Volume Information"], Category = Category.Leftovers, Suggest = true, Action = ActionKind.OpenTool, Tool = "SystemPropertiesProtection.exe", ToolLabel = "Computerschutz öffnen" },
        new("hibernate", "Ruhezustand", Safety.Check,
            "Hierhin schreibt Windows den Arbeitsspeicher, wenn der PC in den Ruhezustand geht. Auch der Schnellstart benutzt diese Datei.",
            "Der Ruhezustand fällt weg und der PC startet etwas langsamer. Die Datei nie von Hand löschen. Abschalten geht in der Eingabeaufforderung als Administrator mit: powercfg /hibernate off")
        { FilePaths = ["hiberfil.sys"], Category = Category.System, Suggest = true },
        new("iphone", "Sicherungen von iPhone und iPad", Safety.Check,
            "Komplette Sicherungen deiner Apple-Geräte, die auf diesem PC liegen. Jedes Gerät hat seinen eigenen Ordner.",
            "Eine gelöschte Sicherung ist weg. Prüfe zuerst, ob es eine neuere gibt oder iCloud sichert. Löschen geht in der App „Apple-Geräte“ oder in iTunes.")
        { Folders = [Roaming + @"Apple Computer\MobileSync\Backup", User + @"Apple\MobileSync\Backup"], Category = Category.Leftovers, EachChild = true, Suggest = true },
        new("spotify", "Zwischenspeicher von Spotify", Safety.Check,
            "Lieder, die Spotify zwischengespeichert oder für offline geladen hat.",
            "Offline-Lieder musst du eventuell neu laden. Playlists bleiben. Beende Spotify vorher.")
        { Folders = [Local + @"Spotify\Storage", Local + @"Spotify\Data", Local + @"Packages\SpotifyAB.SpotifyMusic_*\LocalCache\Spotify\Data"], Category = Category.Cache, Suggest = true, Action = ActionKind.Delete },
        new("gpu-installer", "Entpackte Grafiktreiber", Safety.Check,
            "Installationsdateien früherer Grafiktreiber. Der Treiber selbst liegt woanders und läuft ohne sie.",
            "Der installierte Treiber bleibt. Für eine Neuinstallation lädst du ihn neu herunter.")
        { Folders = [@"NVIDIA\DisplayDriver", @"ProgramData\NVIDIA Corporation\Downloader", "AMD"], Category = Category.Leftovers, Suggest = true, Action = ActionKind.Delete, NeedsAdmin = true },
        new("steam-downloading", "Unfertige Steam-Downloads", Safety.Check,
            "Spiele und Updates, die Steam noch lädt oder deren Download abgebrochen wurde.",
            "Brich den Download in Steam unter „Downloads“ ab, dann räumt Steam selbst auf.")
        { Folders = [@"**\steamapps\downloading", @"Program Files (x86)\Steam\steamapps\downloading", @"Program Files\Steam\steamapps\downloading"], Category = Category.Games, Suggest = true, Action = ActionKind.OpenTool, Tool = "steam://open/downloads", ToolLabel = "Downloads in Steam öffnen" },
        new("node-modules", "Pakete alter Webprojekte", Safety.Check,
            "Der Ordner „node_modules“ enthält heruntergeladene Bausteine eines Programmierprojekts. Er wird schnell riesig.",
            "Dein eigener Code bleibt. Mit „npm install“ kommen die Pakete zurück, bevor du am Projekt weiterarbeitest.")
        { Folders = [@"**\node_modules"], NeedsSibling = "package.json", Category = Category.Development, Suggest = true, Action = ActionKind.Delete },
        new("cargo-target", "Kompilierte Rust-Projekte", Safety.Check,
            "Der Ordner „target“ enthält Zwischenergebnisse beim Übersetzen eines Rust-Projekts.",
            "Dein eigener Code bleibt. Der nächste Build dauert länger, fertige Programme darin sind weg.")
        { Folders = [@"**\target"], NeedsSibling = "Cargo.toml", Category = Category.Development, Suggest = true, Action = ActionKind.Delete },
        new("dev-packages", "Paketlager für Entwicklung", Safety.Check,
            "Bibliotheken, die NuGet, Gradle, Maven, Cargo, pnpm und ähnliche Werkzeuge für deine Projekte geladen haben.",
            "Die Werkzeuge laden sie bei Bedarf neu. Selbst hineingelegte Pakete kämen nicht zurück.")
        { Folders = [User + @".nuget\packages", User + @".gradle\caches", User + @".m2\repository", User + @".cargo\registry", Local + @"pnpm\store", Local + "ms-playwright"], Category = Category.Development, Suggest = true, Action = ActionKind.Delete },
        new("docker", "Docker", Safety.Check,
            "In einer großen Datei stecken alle Images, Container und Volumes von Docker.",
            "Lösche diese Datei nie von Hand, sonst sind auch deine Volumes weg. In Docker Desktop kannst du unter „Troubleshoot“ gezielt aufräumen.")
        { Folders = [Local + @"Docker\wsl"], Category = Category.Development, Suggest = true },
        new("ollama", "KI-Modelle von Ollama", Safety.Check,
            "Heruntergeladene Sprachmodelle. Einzelne belegen oft mehrere Gigabyte.",
            "Entferne nicht mehr gebrauchte Modelle mit „ollama rm Modellname“. Du kannst sie jederzeit neu laden.")
        { Folders = [User + @".ollama\models"], Category = Category.Development, Suggest = true },
        new("ai-models", "Weitere KI-Modelle", Safety.Check,
            "Modelle, die LM Studio, Hugging Face und ähnliche Programme heruntergeladen haben.",
            "Die Programme laden sie bei Bedarf neu. Selbst erstellte Modelle kämen nicht zurück.")
        { Folders = [User + @".lmstudio\models", User + @".cache\lm-studio\models", User + @".cache\huggingface", User + @".cache\torch"], Category = Category.Development, Suggest = true, Action = ActionKind.Delete },
        ProbablyCache,

        // Finger weg: Windows
        new("pagefile", "Auslagerungsdatei", Safety.Keep,
            "Reicht der Arbeitsspeicher nicht, lagert Windows hierhin aus. Windows passt die Größe selbst an.",
            "Ohne sie können Programme abstürzen. Lass sie, wie sie ist.")
        { FilePaths = ["pagefile.sys", "swapfile.sys"], Category = Category.System },
        Describe("windows", "Windows", "Das Betriebssystem. Etwa 20 bis 40 GB sind normal.",
            "Lösche hier nichts von Hand. Was gefahrlos weg kann, steht unter „Platz schaffen“.", "Windows") with { Category = Category.System, EachChild = true },
        new("winsxs", "Windows-Komponentenspeicher (WinSxS)", Safety.Keep,
            "Hier liegen die Bausteine, aus denen Windows sich repariert und aktualisiert. Der Explorer zeigt den Ordner viel zu groß an, weil er mehrfach verlinkte Dateien doppelt zählt. Die Speicherlupe zählt jede nur einmal.",
            "Von Hand löschen kann Windows unbrauchbar machen. Alte Teile entfernt die Speicherverwaltung unter „Temporäre Dateien“ als „Windows Update-Bereinigung“.")
        { Folders = [@"Windows\WinSxS"], Category = Category.System, Action = ActionKind.OpenTool, Tool = Storage, ToolLabel = StorageLabel },
        Describe("system32", "Windows-Systemdateien", "Der Kern von Windows: Programme, Bibliotheken und Treiber.",
            "Ohne diese Dateien startet der PC nicht mehr.", @"Windows\System32", @"Windows\SysWOW64") with { Category = Category.System },
        Describe("driverstore", "Treiberspeicher", "Alle Treiber, die Windows bereithält, oft auch ältere Grafiktreiber.",
            "Von Hand löschen kann Geräte lahmlegen. Alte Pakete entfernt die Speicherverwaltung als „Gerätetreiberpakete“.",
            @"Windows\System32\DriverStore") with { Category = Category.System },
        Describe("installer", "Installationsdatenbank", "Windows braucht diese Dateien, um Programme zu reparieren, zu aktualisieren oder zu entfernen.",
            "Fehlen sie, lassen sich Programme nicht mehr sauber deinstallieren.", @"Windows\Installer", @"ProgramData\Package Cache") with { Category = Category.System },
        Describe("containers", "Windows-Sandbox und Container", "Grundbausteine, aus denen Windows abgeschottete Umgebungen baut, etwa für Windows-Sandbox oder Docker mit Windows-Containern.",
            "Nicht von Hand löschen. Brauchst du Windows-Sandbox und Container nicht, schalte sie unter „Windows-Features aktivieren oder deaktivieren“ ab.",
            @"ProgramData\Microsoft\Windows\Containers") with { Category = Category.System },
        Describe("recovery", "Wiederherstellungsumgebung", "Damit repariert sich Windows, wenn es nicht mehr startet.",
            "Ohne sie fehlt dir im Notfall die Reparatur.", "Recovery", "$WinREAgent", "Boot", "EFI") with { Category = Category.System },

        // Programme und Spiele
        new("programs", "Installierte Programme", Safety.Keep,
            "Jeder Unterordner gehört zu einem installierten Programm.",
            "Lösche Programmordner nicht von Hand, sonst bleiben Reste zurück. Deinstalliere, was du nicht brauchst.")
        { Folders = ["Program Files", "Program Files (x86)", Local + "Programs"], Category = Category.Programs, EachChild = true, Action = ActionKind.OpenTool, Tool = Apps, ToolLabel = AppsLabel },
        new("store-apps", "Apps aus dem Microsoft Store", Safety.Keep,
            "Hier liegen Apps und Spiele aus dem Microsoft Store.",
            "Deinstalliere sie über die Windows-Einstellungen, der Ordner selbst ist geschützt.")
        { Folders = [@"Program Files\WindowsApps"], Category = Category.Programs, EachChild = true, Action = ActionKind.OpenTool, Tool = Apps, ToolLabel = AppsLabel },
        new("steam-games", "Steam-Spiele", Safety.Keep,
            "Jeder Unterordner ist ein installiertes Spiel.",
            "Deinstalliere Spiele in Steam. Du kannst sie jederzeit neu laden, Spielstände liegen oft zusätzlich in der Steam-Cloud.")
        { Folders = [@"**\steamapps\common", @"Program Files (x86)\Steam\steamapps\common", @"Program Files\Steam\steamapps\common"], Category = Category.Games, EachChild = true, Action = ActionKind.OpenTool, Tool = "steam://open/games", ToolLabel = "Steam-Bibliothek öffnen" },
        new("steam-workshop", "Steam-Workshop", Safety.Keep,
            "Mods und Erweiterungen, die du im Steam-Workshop abonniert hast.",
            "Bestelle Inhalte in Steam ab, dann entfernt Steam sie selbst.")
        { Folders = [@"**\steamapps\workshop", @"Program Files (x86)\Steam\steamapps\workshop", @"Program Files\Steam\steamapps\workshop"], Category = Category.Games },
        new("games", "Installierte Spiele", Safety.Keep,
            "Jeder Unterordner ist ein Spiel oder gehört zum Spiele-Starter.",
            "Deinstalliere Spiele in ihrem Starter oder in den Windows-Einstellungen, nicht von Hand.")
        {
            Folders =
            [
                "XboxGames", @"Program Files\Epic Games", @"Program Files (x86)\Epic Games", "Epic Games", "EpicGames", "Riot Games", @"Program Files\Riot Games",
                @"Program Files (x86)\GOG Galaxy\Games", "GOG Games", @"Program Files\EA Games", @"Program Files (x86)\Origin Games",
                @"Program Files (x86)\Ubisoft\Ubisoft Game Launcher\games", @"Program Files (x86)\Battle.net", "Games", "Spiele",
                Roaming + ".minecraft", Local + "Roblox", Local + "FortniteGame",
            ],
            Category = Category.Games, EachChild = true, Action = ActionKind.OpenTool, Tool = Apps, ToolLabel = AppsLabel,
        },

        // App-Daten
        Describe("appdata", "App-Daten", "Einstellungen, Datenbanken und Zwischenspeicher deiner Programme. Jeder Unterordner gehört zu einer App.",
            "Beim Löschen gehen Einstellungen oder Anmeldungen verloren. Räume lieber in der App selbst auf.",
            User + "AppData") with { Category = Category.AppData },
        Describe("appdata-parts", "App-Daten", "Jeder Unterordner gehört zu einer App oder ihrem Hersteller.",
            "Beim Löschen gehen Einstellungen oder Anmeldungen verloren. Räume lieber in der App selbst auf.",
            Local.TrimEnd('\\'), Roaming.TrimEnd('\\'), User + @"AppData\LocalLow") with { Category = Category.AppData, EachChild = true },
        Describe("packages", "Daten von Store-Apps", "Jeder Unterordner enthält die Daten einer App aus dem Microsoft Store.",
            "Beim Löschen gehen Einstellungen und lokale Inhalte der App verloren.", Local + "Packages") with { Category = Category.AppData, EachChild = true },
        Describe("programdata", "Gemeinsame App-Daten", "Daten, die Programme für alle Benutzer dieses PCs ablegen.",
            "Programme können danach nicht mehr funktionieren.", "ProgramData") with { Category = Category.AppData, EachChild = true },
        Describe("wsl", "Linux unter Windows", "In dieser Datei steckt ein ganzes Linux mit all deinen Dateien darin.",
            "Löschst du sie, ist dieses Linux weg. Räume innerhalb von Linux auf.") with
            { FilePaths = [Local + @"Packages\*\LocalState\ext4.vhdx", Local + @"wsl\*\ext4.vhdx"], Category = Category.Development },
        Describe("outlook", "Outlook-Postfach", "Eine lokale Kopie deiner E-Mails.",
            "Lokale Postfächer (.pst) gibt es oft nur hier. Verkleinere sie in Outlook.", Local + @"Microsoft\Outlook") with { Category = Category.AppData },

        // Eigene Dateien, nur erklärt
        Describe("users", "Benutzer", "Für jedes Konto auf diesem PC gibt es hier einen Ordner.", "Hier liegen eure eigenen Dateien.", "Users") with { Safety = Safety.Check },
        new("downloads", "Downloads", Safety.Check, "Alles, was du aus dem Internet geladen hast. Hier sammelt sich oft Vergessenes.",
            "Prüfe einzeln, was du noch brauchst.") { Folders = [User + "Downloads"] },
        new("onedrive", "OneDrive", Safety.Check, "Deine Dateien aus der Microsoft-Cloud. Hier zählt nur, was wirklich auf diesem PC liegt.",
            "Nicht löschen, sonst verschwinden die Dateien auch online. Rechtsklick im Explorer und „Speicherplatz freigeben“ behält sie in der Cloud.")
            { Folders = [User + "OneDrive*"] },
        Describe("desktop", "Desktop", "Alles, was auf deinem Desktop liegt.", "Das sind deine eigenen Dateien.", User + "Desktop") with { Safety = Safety.Check },
        Describe("documents", "Dokumente", "Deine Dokumente. Auch manche Spiele legen hier Spielstände ab.", "Das sind deine eigenen Dateien.", User + "Documents") with { Safety = Safety.Check },
        Describe("pictures", "Bilder", "Deine Fotos und Bilder.", "Das sind deine eigenen Dateien.", User + "Pictures") with { Safety = Safety.Check },
        Describe("videos", "Videos", "Deine Videos und oft auch Bildschirmaufnahmen von Spielen.", "Das sind deine eigenen Dateien.", User + "Videos") with { Safety = Safety.Check },
        Describe("music", "Musik", "Deine Musik.", "Das sind deine eigenen Dateien.", User + "Music") with { Safety = Safety.Check },
    ];
}

public static class Categories
{
    public static string Title(Category category) => category switch
    {
        Category.System => "Windows",
        Category.Games => "Spiele",
        Category.Programs => "Programme",
        Category.Cache => "Cache und Temporäres",
        Category.Media => "Fotos, Videos, Musik",
        Category.AppData => "App-Daten",
        Category.Development => "Entwicklung und KI",
        Category.Leftovers => "Papierkorb und Sicherungen",
        Category.Files => "Dokumente und Sonstiges",
        _ => "Nicht einsehbar",
    };

    public static string Explain(Category category) => category switch
    {
        Category.System => "Das Betriebssystem mit Auslagerungsdatei und Ruhezustand. Hier lässt sich wenig holen, und von Hand löschen ist riskant.",
        Category.Games => "Installierte Spiele. Was du nicht mehr spielst, kannst du deinstallieren und später neu laden.",
        Category.Programs => "Installierte Programme. Deinstalliere, was du nicht mehr brauchst.",
        Category.Cache => "Zwischenspeicher und Reste. Das meiste davon legen Apps von selbst wieder an.",
        Category.Media => "Deine eigenen Medien. Verschieb sie auf eine externe Festplatte, wenn du sie selten brauchst.",
        Category.AppData => "Einstellungen und Daten deiner Programme. Räume sie am besten in der jeweiligen App auf.",
        Category.Development => "Programmierprojekte, Pakete, virtuelle Linux-Systeme und KI-Modelle.",
        Category.Leftovers => "Gelöschtes, alte Windows-Versionen, Wiederherstellungspunkte und Handy-Sicherungen. Hier steckt oft viel Platz.",
        Category.Files => "Dokumente, Archive und alles, was keiner anderen Gruppe zugeordnet ist.",
        _ => "Belegter Platz, den Windows ohne Administratorrechte nicht zeigt, dazu die Verwaltung des Dateisystems. Oft sind es Wiederherstellungspunkte.",
    };
}
