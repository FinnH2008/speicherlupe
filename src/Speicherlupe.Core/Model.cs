namespace Speicherlupe.Core;

/// <summary>Womit Speicherplatz belegt ist. Die Reihenfolge ist die im Balken.</summary>
public enum Category { System, Games, Programs, Cache, Media, AppData, Development, Leftovers, Files, Hidden }

public enum FileKind { Other, Video, Image, Audio, Document, Archive, Installer, DiskImage, AiModel, Program }

/// <summary>Wie sicher sich etwas löschen lässt.</summary>
public enum Safety { Safe, Check, Keep }

/// <summary>Was die App zu einem Fund anbieten kann.</summary>
public enum ActionKind
{
    /// <summary>Nur erklären.</summary>
    None,
    /// <summary>Inhalt des Ordners oder die Datei löschen.</summary>
    Delete,
    /// <summary>Papierkorb leeren.</summary>
    EmptyBin,
    /// <summary>Ein Windows-Werkzeug öffnen, das es sicher erledigt.</summary>
    OpenTool,
}

public enum ScanProblem { None, Denied, Failed }

/// <summary>Kleine Dateien eines Ordners, je Dateiart zusammengefasst.</summary>
public struct SmallFiles
{
    public FileKind Kind;
    public int Count;
    public long Size;
}

public sealed class FileEntry
{
    public required string Name { get; init; }
    public required DirNode Folder { get; init; }
    /// <summary>Belegter Platz auf der Platte.</summary>
    public required long Size { get; init; }
    /// <summary>Größe laut Datei. Weicht bei komprimierten oder Cloud-Dateien ab.</summary>
    public required long Length { get; init; }
    public required DateTime Modified { get; init; }
    public Rule? Rule { get; internal set; }
    public Category Category { get; internal set; }
    public string Path => System.IO.Path.Combine(Folder.Path, Name);
    public FileKind Kind => FileKinds.Of(Name);
}

public sealed class DirNode
{
    public DirNode(string name, DirNode? parent) { Name = name; Parent = parent; }

    /// <summary>Ordnername, bei der Wurzel der ganze Pfad.</summary>
    public string Name { get; }
    public DirNode? Parent { get; internal set; }
    public List<DirNode> Folders { get; internal set; } = [];
    /// <summary>Nur Dateien ab <see cref="Scanner.BigFile"/>, der Rest steckt in <see cref="Small"/>.</summary>
    public List<FileEntry> Files { get; internal set; } = [];
    public SmallFiles[] Small { get; internal set; } = [];
    public ScanProblem Problem { get; internal set; }

    /// <summary>Neueste Änderung einer Datei direkt in diesem Ordner.</summary>
    internal DateTime OwnNewest;

    public long Size { get; internal set; }
    public long FileCount { get; internal set; }
    public DateTime Newest { get; internal set; }

    /// <summary>Regel, die genau diesen Ordner beschreibt.</summary>
    public Rule? Rule { get; internal set; }
    /// <summary>Festgelegte Kategorie, sonst entscheidet die Dateiart.</summary>
    public Category? Category { get; internal set; }
    internal int Index;

    public long OwnSize => Files.Sum(f => f.Size) + Small.Sum(s => s.Size);

    public string Path
    {
        get
        {
            var parts = new Stack<string>();
            for (var node = this; node is not null; node = node.Parent) parts.Push(node.Name);
            return System.IO.Path.Combine([.. parts]);
        }
    }

    /// <summary>Die nächste Regel auf diesem Ordner oder darüber.</summary>
    public Rule? NearestRule
    {
        get
        {
            for (var node = this; node is not null; node = node.Parent)
                if (node.Rule is not null) return node.Rule;
            return null;
        }
    }

    public bool IsInside(DirNode other)
    {
        for (var node = this; node is not null; node = node.Parent)
            if (node == other) return true;
        return false;
    }

    /// <summary>Alle Ordner ab hier, Eltern immer vor ihren Kindern.</summary>
    public List<DirNode> Flatten()
    {
        var all = new List<DirNode> { this };
        for (var i = 0; i < all.Count; i++) all.AddRange(all[i].Folders);
        return all;
    }
}

public sealed record VolumeInfo(string Root, string Label, long Total, long Free)
{
    public long Used => Total - Free;
    public double UsedShare => Total > 0 ? (double)Used / Total : 0;

    public static VolumeInfo? Of(string path)
    {
        try
        {
            var root = Path.GetPathRoot(Path.GetFullPath(path));
            if (string.IsNullOrEmpty(root)) return null;
            var drive = new DriveInfo(root);
            return new VolumeInfo(root, drive.VolumeLabel, drive.TotalSize, drive.TotalFreeSpace);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }
}
