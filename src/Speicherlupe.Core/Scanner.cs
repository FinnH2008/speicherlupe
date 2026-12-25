using System.Collections.Concurrent;

namespace Speicherlupe.Core;

public sealed class ScanProgress
{
    internal long FilesRaw, BytesRaw;
    public long Files => Interlocked.Read(ref FilesRaw);
    public long Bytes => Interlocked.Read(ref BytesRaw);
    public string Current { get; internal set; } = "";
}

/// <summary>Liest einen Ordnerbaum mit mehreren Fäden gleichzeitig ein.</summary>
public sealed class Scanner(IDirectoryReader? reader = null)
{
    /// <summary>Ab hier merkt sich der Baum jede Datei einzeln.</summary>
    public const long BigFile = 1024 * 1024;

    private readonly IDirectoryReader _reader = reader ?? DirectoryReaders.ForThisSystem();

    public DirNode Scan(string path, ScanProgress? progress = null, CancellationToken cancel = default)
    {
        var root = new DirNode(IsDrivePath(path) ? path : Path.GetFullPath(path), null);
        var run = new Run(_reader, progress ?? new ScanProgress(), cancel);
        run.Work([(root, root.Name)]);
        // WinSxS besteht fast nur aus Verweisen auf Dateien, die auch anderswo liegen.
        // Als Letztes gelesen, zählt dort nur, was es wirklich zusätzlich kostet.
        run.Work(run.Later);
        Tree.Recount(root);
        return root;
    }

    private static bool IsDrivePath(string path) => path.Length >= 3 && path[1] == ':' && path[2] == '\\' && char.IsAsciiLetter(path[0]);

    private sealed class Run(IDirectoryReader reader, ScanProgress progress, CancellationToken cancel)
    {
        private readonly HashSet<long>[] _seen = [.. Enumerable.Range(0, 64).Select(_ => new HashSet<long>())];
        public List<(DirNode, string)> Later { get; } = [];
        private bool _deferring = true;

        public void Work(IReadOnlyCollection<(DirNode, string)> start)
        {
            if (start.Count == 0) return;
            using var queue = new BlockingCollection<(DirNode Node, string Path)>(new ConcurrentStack<(DirNode, string)>());
            var open = start.Count;
            foreach (var item in start.ToArray()) queue.Add(item, cancel);
            _deferring = start != Later;

            void Loop()
            {
                var entries = new List<RawEntry>();
                foreach (var (node, path) in queue.GetConsumingEnumerable(cancel))
                {
                    ReadOne(node, path, entries);
                    foreach (var child in node.Folders)
                    {
                        var childPath = Path.Join(path, child.Name);
                        if (_deferring && child.Name.Equals("WinSxS", StringComparison.OrdinalIgnoreCase))
                        {
                            lock (Later) Later.Add((child, childPath));
                            continue;
                        }
                        Interlocked.Increment(ref open);
                        queue.Add((child, childPath), cancel);
                    }
                    if (Interlocked.Decrement(ref open) == 0) queue.CompleteAdding();
                }
            }

            // Meist wartet ein Faden auf die Platte, deshalb mehr Fäden als Kerne.
            var workers = Enumerable.Range(0, Math.Clamp(Environment.ProcessorCount * 2, 8, 32))
                .Select(_ => Task.Factory.StartNew(Loop, cancel, TaskCreationOptions.LongRunning, TaskScheduler.Default))
                .ToArray();
            try { Task.WaitAll(workers); }
            catch (AggregateException e)
            {
                cancel.ThrowIfCancellationRequested();
                throw new IOException("Die Analyse ist fehlgeschlagen.", e.GetBaseException());
            }
        }

        private void ReadOne(DirNode node, string path, List<RawEntry> entries)
        {
            entries.Clear();
            try { reader.Read(path, entries); }
            catch (UnauthorizedAccessException) { node.Problem = ScanProblem.Denied; }
            catch (IOException) { node.Problem = ScanProblem.Failed; }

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
