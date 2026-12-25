using System.Collections.Frozen;

namespace Speicherlupe.Core;

public static class FileKinds
{
    private static readonly FrozenDictionary<string, FileKind> ByExtension = Build();
    private static readonly FrozenDictionary<string, FileKind>.AlternateLookup<ReadOnlySpan<char>> Lookup =
        ByExtension.GetAlternateLookup<ReadOnlySpan<char>>();

    private static FrozenDictionary<string, FileKind> Build()
    {
        var map = new Dictionary<string, FileKind>(StringComparer.OrdinalIgnoreCase);
        void Add(FileKind kind, string extensions)
        {
            foreach (var extension in extensions.Split(' ')) map[extension] = kind;
        }
        Add(FileKind.Video, "mp4 mkv avi mov wmv webm m4v mpg mpeg flv mts m2ts vob 3gp");
        Add(FileKind.Image, "jpg jpeg png gif bmp tif tiff webp heic heif raw cr2 cr3 nef arw dng orf rw2 psd xcf svg avif");
        Add(FileKind.Audio, "mp3 flac wav aac m4a ogg opus wma aiff alac ape");
        Add(FileKind.Document, "pdf doc docx xls xlsx ppt pptx odt ods odp txt rtf md epub csv pst ost one");
        Add(FileKind.Archive, "zip rar 7z tar gz bz2 xz zst tgz cab");
        Add(FileKind.Installer, "msi msix msixbundle appx appxbundle msu");
        Add(FileKind.DiskImage, "iso img vhd vhdx vmdk vdi qcow2 wim esd");
        Add(FileKind.AiModel, "gguf safetensors ckpt onnx");
        Add(FileKind.Program, "exe dll sys");
        return map.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    public static FileKind Of(ReadOnlySpan<char> name)
    {
        var dot = name.LastIndexOf('.');
        return dot >= 0 && Lookup.TryGetValue(name[(dot + 1)..], out var kind) ? kind : FileKind.Other;
    }

    public static string Label(FileKind kind) => kind switch
    {
        FileKind.Video => "Videos",
        FileKind.Image => "Bilder",
        FileKind.Audio => "Musik und Ton",
        FileKind.Document => "Dokumente",
        FileKind.Archive => "Archive",
        FileKind.Installer => "Installationsdateien",
        FileKind.DiskImage => "Datenträgerabbilder",
        FileKind.AiModel => "KI-Modelle",
        FileKind.Program => "Programmdateien",
        _ => "Sonstige Dateien",
    };

    /// <summary>Ein Satz, der eine einzelne Datei verständlich macht.</summary>
    public static string Explain(FileKind kind) => kind switch
    {
        FileKind.Video => "Ein Video. Videos gehören fast immer zu den größten Dateien auf einer Festplatte.",
        FileKind.Image => "Ein Bild oder eine Bearbeitungsdatei.",
        FileKind.Audio => "Musik oder eine Tonaufnahme.",
        FileKind.Document => "Ein Dokument oder ein E-Mail-Postfach (bei .pst und .ost).",
        FileKind.Archive => "Ein gepacktes Archiv. Ist der Inhalt schon entpackt, liegt er doppelt auf der Platte.",
        FileKind.Installer => "Ein Installationspaket. Nach der Installation wird es meist nicht mehr gebraucht.",
        FileKind.DiskImage => "Ein Abbild einer CD, einer Festplatte oder einer virtuellen Maschine. In einer virtuellen Maschine kann ein ganzer Computer mit eigenen Dateien stecken.",
        FileKind.AiModel => "Ein KI-Modell. Es lässt sich in der Regel wieder herunterladen.",
        FileKind.Program => "Ein Teil eines Programms oder ein heruntergeladenes Installationsprogramm.",
        _ => "Zu dieser Dateiart kennt die Speicherlupe keine Erklärung. Schau nach, zu welchem Programm der Ordner gehört.",
    };

    internal static Category CategoryOf(FileKind kind) => kind switch
    {
        FileKind.Video or FileKind.Image or FileKind.Audio => Category.Media,
        FileKind.AiModel => Category.Development,
        _ => Category.Files,
    };
}
