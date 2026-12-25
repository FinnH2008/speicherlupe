namespace Speicherlupe.Core;

/// <summary>Ein Posten innerhalb einer Kategorie, etwa ein Spiel oder ein eigener Ordner.</summary>
public sealed record Item(string Name, long Size, DirNode? Folder, FileEntry? File)
{
    public string Path => Folder?.Path ?? File?.Path ?? "";
}

public sealed record CategorySummary(Category Category, long Size, IReadOnlyList<Item> Items)
{
    public string Title => Categories.Title(Category);
}

/// <summary>Ein einzelner Ort, den man löschen könnte.</summary>
public sealed record Target(DirNode? Folder, FileEntry? File)
{
    public string Path => Folder?.Path ?? File!.Path;
    public long Size => Folder?.Size ?? File!.Size;
    public DateTime Modified => Folder?.Newest ?? File!.Modified;
}

/// <summary>Eine Möglichkeit, Platz zu schaffen.</summary>
public sealed record Finding(Rule Rule, IReadOnlyList<Target> Targets)
{
    public long Size { get; } = Targets.Sum(t => t.Size);
}

public sealed record Explanation(string Title, string What, string Consequence, Safety Safety, Rule? Rule);

public sealed class DiskReport
{
    public required DirNode Root { get; init; }
    public required VolumeInfo? Volume { get; init; }
    /// <summary>Nur bei ganzen Laufwerken stimmt „belegt“ mit dem Laufwerk überein.</summary>
    public required bool WholeVolume { get; init; }
    public required IReadOnlyList<CategorySummary> Categories { get; init; }
    public required IReadOnlyList<Finding> Findings { get; init; }
    public required IReadOnlyList<FileEntry> LargestFiles { get; init; }
    public required int DeniedFolders { get; init; }

    /// <summary>Alles Belegte, auch das, was sich nicht lesen ließ.</summary>
    public long Total => Categories.Sum(c => c.Size);
    public long Sum(Safety safety) => Findings.Where(f => f.Rule.Safety == safety).Sum(f => f.Size);

    public string Headline
    {
        get
        {
            if (!WholeVolume || Volume is null) return $"Dieser Ordner belegt {Texts.Size(Total)}";
            var name = Volume.Root.TrimEnd('\\', '/');
            var state = Volume.UsedShare switch
            {
                >= 0.95 => "ist voll",
                >= 0.85 => "ist fast voll",
                >= 0.65 => "ist gut gefüllt",
                _ => "hat noch viel Platz",
            };
            return $"{name} {state}";
        }
    }

    /// <summary>Die Antwort in ein bis drei Sätzen.</summary>
    public string Answer
    {
        get
        {
            var ranked = Categories.Where(c => c.Size > 0).OrderByDescending(c => c.Size).ToList();
            if (ranked.Count == 0) return "Hier liegt nichts, was Platz belegt.";
            var first = ranked[0];
            var share = Texts.Percent((double)first.Size / Math.Max(1, Total));
            var text = $"Am meisten belegt „{first.Title}“ mit {Texts.Size(first.Size)}, das sind {share}.";
            if (first.Items.Count > 0 && first.Items[0].Size >= first.Size / 10)
                text += $" Der größte Posten darin ist „{first.Items[0].Name}“ mit {Texts.Size(first.Items[0].Size)}.";
            if (ranked.Count > 1)
                text += $" Danach kommt „{ranked[1].Title}“ mit {Texts.Size(ranked[1].Size)}.";
            return text;
        }
    }
}

public static class Analyzer
{
    private const long WorthShowing = 10L * 1024 * 1024;
    private const long Forgotten = 500L * 1024 * 1024;

    public static readonly Rule OldDownloads = new("downloads-old", "Alte Downloads", Safety.Check,
        "Dateien und Ordner in „Downloads“, die laut Datum seit über drei Monaten unverändert sind.",
        "Wähle einzeln aus, was du nicht mehr brauchst. Installationsprogramme kannst du meist neu herunterladen.")
    { Suggest = true, Action = ActionKind.Delete };

    public static readonly Rule ForgottenFiles = new("forgotten", "Große Dateien, lange nicht geändert", Safety.Check,
        "Eigene Dateien ab 500 MB, an denen sich seit über einem Jahr nichts geändert hat. Angesehen haben kannst du sie trotzdem.",
        "Das sind deine eigenen Dateien. Verschieb sie auf eine externe Festplatte, wenn du sie behalten willst.")
    { Suggest = true, Action = ActionKind.Delete };

    private struct Context
    {
        public IReadOnlyList<Matcher.State> States;
        public Category? Category;
        public Rule? Rule;
        public DirNode Item;
        public bool Suggested, AppData, Users, Installed;
        public int Depth;
    }

    /// <param name="exists">Prüft, ob neben einem Ordner eine bestimmte Datei liegt.</param>
    public static DiskReport Analyze(DirNode root, VolumeInfo? volume, DateTime now, Func<string, bool>? exists = null)
    {
        exists ??= File.Exists;
        Tree.Recount(root);
        var nodes = root.Flatten();
        for (var i = 0; i < nodes.Count; i++) nodes[i].Index = i;
        var contexts = new Context[nodes.Count];
        var matcher = new Matcher(KnowledgeBase.All);
        var sizes = new Dictionary<(Category, object), long>();
        var found = new Dictionary<Rule, List<Target>>();
        var files = new List<FileEntry>();
        var denied = 0;

        var prefix = root.Name.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries)
            .Where(p => !p.EndsWith(':')).ToArray();
        var start = new Context { States = matcher.Start, Item = root };
        foreach (var part in prefix) start = Enter(start, root, part);
        root.Rule = prefix.Length > 0 ? start.Rule : null;

        Context Enter(Context parent, DirNode node, string name)
        {
            var states = matcher.Down(parent.States, name, parent.Category, out var hit);
            var here = parent;
            here.States = states;
            here.Depth = parent.Depth + 1;
            if (here.Depth == 1) here.Users = name.Equals("Users", StringComparison.OrdinalIgnoreCase);
            if (hit?.NeedsSibling is { } sibling && (node.Parent is null || !exists(Path.Combine(node.Parent.Path, sibling))))
            {
                hit = null;
                // Ohne Projekt daneben gehört der Ordner zu einem installierten Werkzeug, samt allem darin.
                here.Installed = true;
            }
            if (parent.Installed && hit?.NeedsSibling is not null) hit = null;
            if (hit?.Id == "appdata") here.AppData = true;
            if (hit is null && parent.AppData && KnowledgeBase.CacheNames.Contains(name)) hit = KnowledgeBase.ProbablyCache;
            if (parent.Suggested) hit = null;
            here.Rule = hit;
            here.Category = hit?.Category ?? parent.Category;
            here.Suggested = parent.Suggested || hit?.Suggest == true;
            var own = here.Users ? here.Depth - 2 : here.Depth;
            if (hit?.Category is not null || (parent.Rule?.EachChild == true && parent.Category is not null) || (here.Category is null && own <= 2))
                here.Item = node;
            return here;
        }

        for (var i = 0; i < nodes.Count; i++)
        {
            var node = nodes[i];
            var here = i == 0 ? start : Enter(contexts[node.Parent!.Index], node, node.Name);
            contexts[i] = here;
            node.Rule = here.Rule;
            node.Category = here.Category;
            if (node.Problem == ScanProblem.Denied) denied++;
            if (here.Rule is { Suggest: true } rule && node.Size > 0) Offer(rule, node);

            foreach (var file in node.Files)
            {
                files.Add(file);
                file.Rule = here.Suggested ? null : Matcher.File(here.States, file.Name);
                file.Category = file.Rule?.Category ?? here.Category ?? FileKinds.CategoryOf(file.Kind);
                Count(file.Category, file.Rule is null ? here.Item : file, file.Size);
                if (file.Rule is { Suggest: true } fileRule) Add(fileRule, new(null, file));
                else if (file.Rule is null && here.Category is null && file.Size >= Forgotten && file.Modified < now.AddDays(-365) && !InDownloads(node))
                    Add(ForgottenFiles, new(null, file));
            }
            foreach (var small in node.Small)
                Count(here.Category ?? FileKinds.CategoryOf(small.Kind), here.Item, small.Size);

            if (here.Rule?.Id == "downloads")
            {
                var limit = now.AddDays(-90);
                foreach (var folder in node.Folders)
                    if (folder.Size > 0 && folder.Newest < limit) Add(OldDownloads, new(folder, null));
                foreach (var file in node.Files)
                    if (file.Modified < limit) Add(OldDownloads, new(null, file));
            }
        }

        void Count(Category category, object item, long size)
        {
            if (size == 0) return;
            System.Runtime.InteropServices.CollectionsMarshal.GetValueRefOrAddDefault(sizes, (category, item), out _) += size;
        }

        void Offer(Rule rule, DirNode node)
        {
            if (rule.EachChild) foreach (var child in node.Folders) Add(rule, new(child, null));
            else Add(rule, new(node, null));
        }

        void Add(Rule rule, Target target)
        {
            if (target.Size <= 0) return;
            if (!found.TryGetValue(rule, out var list)) found[rule] = list = [];
            list.Add(target);
        }

        var categories = sizes.GroupBy(s => s.Key.Item1).Select(g => new CategorySummary(g.Key, g.Sum(s => s.Value),
            [.. g.OrderByDescending(s => s.Value).Select(s => ToItem(s.Key.Item2, s.Value, contexts))])).ToList();

        var whole = volume is not null && prefix.Length == 0;
        if (whole && volume!.Used - root.Size is > 0 and var hidden)
            categories.Add(new(Category.Hidden, hidden, []));

        return new DiskReport
        {
            Root = root,
            Volume = volume,
            WholeVolume = whole,
            Categories = [.. categories.OrderBy(c => c.Category)],
            Findings = [.. found.Select(f => new Finding(f.Key, [.. f.Value.OrderByDescending(t => t.Size)]))
                .Where(f => f.Size >= WorthShowing).OrderBy(f => f.Rule.Safety).ThenByDescending(f => f.Size)],
            LargestFiles = [.. files.OrderByDescending(f => f.Size).Take(300)],
            DeniedFolders = denied,
        };
    }

    private static bool InDownloads(DirNode node)
    {
        for (var at = node; at is not null; at = at.Parent) if (at.Rule?.Id == "downloads") return true;
        return false;
    }

    private static Item ToItem(object key, long size, Context[] contexts)
    {
        if (key is FileEntry file) return new(file.Rule?.Title ?? file.Name, size, null, file);
        var node = (DirNode)key;
        if (node.Parent is null) return new("Direkt in " + node.Name, size, node, null);
        var parentIsList = node.Parent.Rule?.EachChild == true;
        if (node.Rule is { } rule && (rule.Category is not null || !parentIsList))
            return new(rule.NeedsSibling is null ? rule.Title : $"{node.Parent.Name} › {node.Name}", size, node, null);
        if (node.Category is null)
        {
            var context = contexts[node.Index];
            var own = context.Users ? context.Depth - 2 : context.Depth;
            return new(own == 2 ? $"{Pretty(node.Parent)} › {node.Name}" : Pretty(node), size, node, null);
        }
        return new(Pretty(node), size, node, null);
    }

    /// <summary>Ein Name, den man lesen kann. Store-Apps heißen auf der Platte zum Beispiel „Microsoft.Photos_8wekyb3d8bbwe“.</summary>
    public static string Pretty(DirNode node)
    {
        if (node.Rule is { EachChild: false, Category: null } rule) return rule.Title;
        var parent = node.Parent?.Rule?.Id;
        return parent is "packages" or "store-apps" ? node.Name.Split('_')[0] : node.Name;
    }

    public static Explanation Explain(DirNode node)
    {
        if (node.Rule is { } own) return new(own.Title, own.What, own.Consequence, own.Safety, own);
        if (node.Parent is null)
            return new(node.Name.TrimEnd('\\'), "Hier siehst du alles, was untersucht wurde, das Größte zuerst.",
                "Wähle links einen Eintrag. Dann steht hier, was es ist und ob es weg kann. Ein Doppelklick öffnet den Ordner.", Safety.Check, null);
        if (node.NearestRule is { Category: null } personal)
            return new(node.Name, (personal.Id == "users" ? "" : $"Liegt in „{personal.Title}“. ") + Mostly(node),
                personal.Id == "users" ? Unknown : personal.Consequence, Safety.Check, null);
        if (node.NearestRule is { } above)
        {
            var app = node;
            while (app.Parent is not null && app.Parent.Rule is null) app = app.Parent;
            var isList = above.EachChild;
            return new(Pretty(node),
                isList
                    ? app == node ? $"Gehört zu „{above.Title}“. {above.What}" : $"Gehört zu „{Pretty(app)}“ in „{above.Title}“."
                    : $"Liegt in „{above.Title}“. {above.What}",
                above.Consequence, above.Safety, above);
        }
        return new(node.Name, "Ein eigener Ordner. " + Mostly(node), Unknown, Safety.Check, null);
    }

    private const string Unknown = "Die Speicherlupe kennt diesen Ordner nicht. Schau hinein, bevor du etwas löschst.";

    public static Explanation Explain(FileEntry file)
    {
        if (file.Rule is { } own) return new(own.Title, own.What, own.Consequence, own.Safety, own);
        if (file.Folder.NearestRule is { Category: not null } above)
            return new(file.Name, above.EachChild && file.Folder.Rule is null ? Explain(file.Folder).What.Replace($"Gehört zu „{above.Title}“. {above.What}", $"Gehört zu „{Pretty(file.Folder)}“ in „{above.Title}“.") : $"Gehört zu „{above.Title}“. {above.What}", above.Consequence, above.Safety, above);
        return new(file.Name, FileKinds.Explain(file.Kind), "Das ist eine eigene Datei. Nur du weißt, ob du sie noch brauchst.", Safety.Check, null);
    }

    private static string Mostly(DirNode node)
    {
        var sums = new Dictionary<FileKind, long>();
        foreach (var at in node.Flatten())
        {
            foreach (var file in at.Files) sums[file.Kind] = sums.GetValueOrDefault(file.Kind) + file.Size;
            foreach (var small in at.Small) sums[small.Kind] = sums.GetValueOrDefault(small.Kind) + small.Size;
        }
        if (sums.Count == 0 || node.Size == 0) return "Er ist leer.";
        var top = sums.MaxBy(s => s.Value);
        return $"Darin sind vor allem: {FileKinds.Label(top.Key)} ({Texts.Percent((double)top.Value / node.Size)}).";
    }
}
