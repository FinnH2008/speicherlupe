using System.Collections.Concurrent;

namespace Speicherlupe.Core;

public sealed class ScanProgress
{
    internal long FilesRaw, BytesRaw;
    public long Files => Interlocked.Read(ref FilesRaw);
    public long Bytes => Interlocked.Read(ref BytesRaw);
    public string Current { get; internal set; } = "";
    internal int OpenRaw;
    /// <summary>Bekannte Ordner, die noch gelesen werden müssen.</summary>
    public int OpenFolders => Volatile.Read(ref OpenRaw);
    /// <summary>Ordner, auf den die Platte gerade auffällig lange warten lässt.</summary>
    public string? WaitingFor { get; internal set; }
    internal int SkippedRaw;
    /// <summary>Ordner, die nicht geantwortet haben und übersprungen wurden.</summary>
    public int Skipped => Volatile.Read(ref SkippedRaw);
}

/// <summary>Liest einen Ordnerbaum mit mehreren Fäden gleichzeitig ein.</summary>
public sealed class Scanner(IDirectoryReader? reader = null, TimeSpan? patience = null)
{
    /// <summary>Ab hier merkt sich der Baum jede Datei einzeln.</summary>
    public const long BigFile = 1024 * 1024;

    /// <summary>So lange darf ein Ordner ohne jede neue Datei auf sich warten lassen.</summary>
    private readonly TimeSpan _patience = patience ?? TimeSpan.FromSeconds(30);
    private readonly IDirectoryReader _reader = reader ?? DirectoryReaders.ForThisSystem();

    public DirNode Scan(string path, ScanProgress? progress = null, CancellationToken cancel = default)
    {
        var full = IsDrivePath(path) ? path : Path.GetFullPath(path);
        var root = new DirNode(new DirectoryInfo(full) is { Exists: true, LinkTarget: not null } link ? link.ResolveLinkTarget(true)?.FullName ?? full : full, null);
        var run = new Run(_reader, progress ?? new ScanProgress(), _patience, cancel);
        run.Work([(root, root.Name)]);
        // WinSxS besteht fast nur aus Verweisen auf Dateien, die auch anderswo liegen.
        // Als Letztes gelesen, zählt dort nur, was es wirklich zusätzlich kostet.
        run.Work(run.Later);
        Tree.Recount(root);
        return root;
    }

    private static bool IsDrivePath(string path) => path.Length >= 3 && path[1] == ':' && path[2] == '\\' && char.IsAsciiLetter(path[0]);

    private sealed class Run(IDirectoryReader reader, ScanProgress progress, TimeSpan patience, CancellationToken cancel)
    {
        private readonly HashSet<long>[] _seen = [.. Enumerable.Range(0, 64).Select(_ => new HashSet<long>())];
        public List<(DirNode, string)> Later { get; } = [];
        private bool _deferring = true;

        /// <summary>Ein Ordner in Arbeit. Entweder der Leser oder der Aufpasser schließt ihn ab, nie beide.</summary>
        private sealed class Job(DirNode node, string path)
        {
            private int _claimed;
            public readonly DirNode Node = node;
            public readonly string Path = path;
            public readonly List<RawEntry> Entries = [];
            public int SeenCount = -1;
            public long SeenAt;
            public bool Claim() => Interlocked.Exchange(ref _claimed, 1) == 0;
        }

        public void Work(IReadOnlyCollection<(DirNode, string)> start)
        {
            if (start.Count == 0) return;
            _deferring = start != Later;
            var queue = new BlockingCollection<(DirNode Node, string Path)>(new ConcurrentStack<(DirNode, string)>());
            var running = new ConcurrentDictionary<Job, byte>();
            using var done = new ManualResetEventSlim();
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            var stopped = stop.Token;
            Exception? failure = null;
            progress.OpenRaw = start.Count;
            foreach (var item in start.ToArray()) queue.Add(item);

            void Finish(Job job)
            {
                foreach (var child in job.Node.Folders)
                {
                    var childPath = Path.Join(job.Path, child.Name);
                    if (_deferring && child.Name.Equals("WinSxS", StringComparison.OrdinalIgnoreCase))
                    {
                        lock (Later) Later.Add((child, childPath));
                        continue;
                    }
                    Interlocked.Increment(ref progress.OpenRaw);
                    queue.Add((child, childPath));
                }
                if (Interlocked.Decrement(ref progress.OpenRaw) == 0) done.Set();
            }

            void Loop()
            {
                try
                {
                    foreach (var (node, path) in queue.GetConsumingEnumerable(stopped))
                    {
                        var job = new Job(node, path);
                        running[job] = 0;
                        var problem = ScanProblem.None;
                        try { reader.Read(path, job.Entries); }
                        catch (UnauthorizedAccessException) { problem = ScanProblem.Denied; }
                        catch (IOException) { problem = ScanProblem.Failed; }
                        running.TryRemove(job, out _);
                        // Zu spät: Der Aufpasser hat den Ordner aufgegeben und schon Ersatz geschickt.
                        if (!job.Claim() || stopped.IsCancellationRequested) return;
                        node.Problem = problem;
                        Apply(node, path, job.Entries);
                        Finish(job);
                    }
                }
                catch (OperationCanceledException) { }
                catch (Exception e)
                {
                    Volatile.Write(ref failure, e);
                    try { done.Set(); } catch (ObjectDisposedException) { }
                }
            }

            void AddWorker() => new Thread(Loop) { IsBackground = true, Name = "Scanner" }.Start();

            // Meist wartet ein Faden auf die Platte, deshalb mehr Fäden als Kerne.
            for (var i = 0; i < Math.Clamp(Environment.ProcessorCount * 2, 8, 32); i++) AddWorker();

            try
            {
                var step = TimeSpan.FromMilliseconds(Math.Clamp(patience.TotalMilliseconds / 10, 10, 1000));
                while (!done.Wait(step, cancel))
                {
                    string? slow = null;
                    foreach (var job in running.Keys)
                    {
                        var now = Environment.TickCount64;
                        // Solange neue Einträge dazukommen, ist der Ordner nur groß und nicht kaputt.
                        if (job.Entries.Count != job.SeenCount) { job.SeenCount = job.Entries.Count; job.SeenAt = now; continue; }
                        var waited = now - job.SeenAt;
                        if (waited > patience.TotalMilliseconds / 6) slow = job.Path;
                        if (waited < patience.TotalMilliseconds || !job.Claim()) continue;
                        running.TryRemove(job, out _);
                        job.Node.Problem = ScanProblem.Failed;
                        Interlocked.Increment(ref progress.SkippedRaw);
                        AddWorker();
                        Finish(job);
                    }
                    progress.WaitingFor = slow;
                }
            }
            finally
            {
                progress.WaitingFor = null;
                stop.Cancel();
            }
            if (Volatile.Read(ref failure) is { } broken) throw new IOException("Die Analyse ist fehlgeschlagen.", broken);
        }

        private void Apply(DirNode node, string path, List<RawEntry> entries)
        {
            Span<SmallFiles> small = stackalloc SmallFiles[Enum.GetValues<FileKind>().Length];
            small.Clear();
            long bytes = 0, files = 0;
            foreach (var entry in entries)
            {
                // Verweise zeigen auf Dateien, die an anderer Stelle schon gezählt werden.
                if (entry.IsLink) continue;
                if (entry.IsFolder)
                {
                    node.Folders.Add(new DirNode(entry.Name, node));
                    continue;
                }
                files++;
                if (entry.Modified > node.OwnNewest) node.OwnNewest = entry.Modified;
                var size = entry.IsCloudOnly ? Math.Min(entry.Allocated, entry.Length) : entry.Allocated;
                if (size > 0 && entry.FileId != 0 && !FirstTime(entry.FileId)) size = 0;
                bytes += size;
                if (size >= BigFile)
                {
                    node.Files.Add(new FileEntry { Name = entry.Name, Folder = node, Size = size, Length = entry.Length, Modified = entry.Modified });
                    continue;
                }
                var kind = FileKinds.Of(entry.Name);
                ref var bucket = ref small[(int)kind];
                bucket.Kind = kind;
                bucket.Count++;
                bucket.Size += size;
            }
            node.Folders.TrimExcess();
            node.Files.TrimExcess();
            var used = 0;
            foreach (var bucket in small) if (bucket.Count > 0) used++;
            if (used > 0)
            {
                node.Small = new SmallFiles[used];
                var at = 0;
                foreach (var bucket in small) if (bucket.Count > 0) node.Small[at++] = bucket;
            }
            Interlocked.Add(ref progress.FilesRaw, files);
            Interlocked.Add(ref progress.BytesRaw, bytes);
            progress.Current = path;
        }

        private bool FirstTime(long id)
        {
            var set = _seen[(int)((ulong)id % 64)];
            lock (set) return set.Add(id);
        }
    }
}

public static class Tree
{
    /// <summary>Rechnet Größen, Anzahl und Datum von unten nach oben neu aus.</summary>
    public static void Recount(DirNode root)
    {
        var all = root.Flatten();
        for (var i = all.Count - 1; i >= 0; i--)
        {
            var node = all[i];
            node.Size = node.OwnSize;
            node.FileCount = node.Files.Count + node.Small.Sum(s => (long)s.Count);
            node.Newest = node.OwnNewest;
            foreach (var child in node.Folders)
            {
                node.Size += child.Size;
                node.FileCount += child.FileCount;
                if (child.Newest > node.Newest) node.Newest = child.Newest;
            }
        }
    }

    /// <summary>Liest den Papierkorb neu ein. Windows legt ihn erst beim ersten Löschen an.</summary>
    public static void RefreshBin(DirNode root, Scanner scanner)
    {
        const string name = "$Recycle.Bin";
        var bin = root.Folders.Find(f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (bin is null)
        {
            if (!Directory.Exists(Path.Join(root.Name, name))) return;
            root.Folders.Add(bin = new DirNode(name, root));
        }
        Refresh(bin, scanner);
    }

    /// <summary>Liest einen Teil des Baums nach dem Löschen neu ein.</summary>
    public static void Refresh(DirNode node, Scanner scanner, CancellationToken cancel = default)
    {
        var path = node.Path;
        if (!Directory.Exists(path))
        {
            node.Parent?.Folders.Remove(node);
            return;
        }
        var fresh = scanner.Scan(path, null, cancel);
        node.Folders = fresh.Folders;
        foreach (var child in node.Folders) child.Parent = node;
        node.Files = [.. fresh.Files.Select(f => new FileEntry { Name = f.Name, Folder = node, Size = f.Size, Length = f.Length, Modified = f.Modified })];
        node.Small = fresh.Small;
        node.OwnNewest = fresh.OwnNewest;
        node.Problem = fresh.Problem;
    }
}
