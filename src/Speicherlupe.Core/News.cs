namespace Speicherlupe.Core;

/// <summary>Kleine Vorschau neben einer Neuigkeit. Die App baut sie aus ihren echten Bausteinen.</summary>
public enum NewsPreview { None, NewsButton, ScanStatus, SkippedFolder }

public sealed record NewsPoint(string Title, string Text, NewsPreview Preview = NewsPreview.None);

public sealed record NewsEntry(Version Version, IReadOnlyList<NewsPoint> Points)
{
    public string Title => $"Neu in Version {Version.ToString(3)}";
}

/// <summary>Was sich je Version geändert hat, die neueste zuerst. Ohne Eintrag für die aktuelle Version schlägt ein Test fehl.</summary>
public static class News
{
    public static readonly IReadOnlyList<NewsEntry> All =
    [
        new(new(1, 1, 0),
        [
            new("Neuigkeiten direkt in der App", "Nach einem Update siehst du beim Öffnen einmal, was sich geändert hat. In den Einstellungen kannst du es jederzeit nachlesen.", NewsPreview.NewsButton),
        ]),
        new(new(1, 0, 1),
        [
            new("Du siehst, was gerade passiert", "Beim Untersuchen steht jetzt da, wie lange es schon läuft, wie viele Ordner noch offen sind und worauf die App wartet.", NewsPreview.ScanStatus),
            new("Klemmende Ordner halten nichts mehr auf", "Antwortet ein Ordner 30 Sekunden lang nicht, wird er übersprungen und in der Ordnerliste gekennzeichnet.", NewsPreview.SkippedFolder),
            new("„Abbrechen“ wirkt sofort", "Auch dann, wenn die Festplatte gerade nicht antwortet."),
        ]),
    ];

    /// <summary>Alles, was seit der zuletzt gesehenen Version dazukam.</summary>
    public static IReadOnlyList<NewsEntry> Since(Version? seen, Version current) =>
        [.. All.Where(e => (seen is null || e.Version > seen) && e.Version <= current)];
}
