<img src="docs/icon.png" width="72" alt="">

# Speicherlupe

Festplatte voll, aber wovon? Die Speicherlupe untersucht ein Laufwerk und erklärt in klaren Worten, was den Platz belegt und was davon weg kann. Eine native App für Windows 10 und 11 (64 Bit).

![Die Übersicht mit erfundenen Beispieldaten](docs/uebersicht.jpg)

## Was sie kann

- **Warum voll?** Eine Antwort in zwei Sätzen, dann alle Gruppen mit ihren größten Posten beim Namen.
- **Platz schaffen:** Vorschläge mit Ersparnis. Zu jedem steht, was es ist und was beim Löschen passiert.
- **Alle Ordner:** jeder Ordner nach Größe, zum Hineinklicken, mit Erklärung.
- **Größte Dateien:** die 300 größten auf einen Blick.

Gelöscht wird nur nach Bestätigung, voreingestellt in den Papierkorb. Windows, Programme und Benutzerkonten sind gesperrt. Es werden keine Daten hochgeladen. Die App fragt nur GitHub nach Updates.

## Warum die Zahlen vom Explorer abweichen können

- Es zählt der wirklich belegte Platz. Cloud-Dateien, die nur online liegen, zählen nicht.
- Mehrfach verlinkte Dateien zählen einmal. Der Explorer zeigt `WinSxS` deshalb viel zu groß an.
- Was Windows ohne Administratorrechte nicht zeigt, steht ehrlich als „Nicht einsehbar“ da.

## Entwickeln

Gebraucht wird das .NET-SDK 10. Kern und Tests laufen auch unter Linux und macOS, die App nur unter Windows.

```
dotnet test
dotnet run --project src/Speicherlupe.App -- --demo
```

`--demo` zeigt eine erfundene Festplatte. Was die App über Ordner weiß, steht in `src/Speicherlupe.Core/Rules.cs`.

Ein Tag wie `v1.0.0` baut den Installer und veröffentlicht ihn als Release. Die Nummer muss zur Version in `Directory.Build.props` passen.
