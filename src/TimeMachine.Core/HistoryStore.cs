using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TimeMachine.Core;

/// <summary>A file as it was in one save. <see cref="Path"/> is relative to its protected folder, with "/" between parts.</summary>
public sealed record FileRecord(string Path, long Size, DateTime MtimeUtc, string Hash);

/// <summary>One protected folder in one save: every file (with its content hash) and every subfolder.</summary>
public sealed record RootTree(string Folder, List<FileRecord> Files, List<string> Dirs);

public sealed record Manifest(string Id, DateTime CreatedUtc, List<RootTree> Roots);

/// <summary>What a save did.</summary>
/// <param name="Created">The new save, or null when nothing had changed since the last one.</param>
/// <param name="CopiedFiles">Files whose content was new and copied.</param>
/// <param name="Skipped">Files that could not be read this time (in use, no access); their previous version stays in history.</param>
public sealed record SaveResult(Snapshot? Created, int CopiedFiles, long CopiedBytes, IReadOnlyList<string> Skipped);

/// <summary>
/// Time Machine's own history of the protected folders, in one folder:
///   objects\ab\abcdef…   each distinct file content once, named by its SHA-256 (read-only)
///   snapshots\&lt;id&gt;.json.gz   one manifest per save: every file's path, size, time and hash
/// A save only copies files whose size or time changed since the previous save, and only when their content is new,
/// so unchanged files cost nothing and identical files are stored once. Deleting a save frees the contents no other save uses.
/// </summary>
public sealed class HistoryStore
{
    private const FileAttributes RecallOnOpen = (FileAttributes)0x40000, RecallOnDataAccess = (FileAttributes)0x400000;

    private readonly string _objects, _snapshots, _tmp;
    private readonly Dictionary<string, Manifest> _cache = new(StringComparer.Ordinal);

    public HistoryStore(string root)
    {
        Root = root;
        _objects = Path.Combine(root, "objects");
        _snapshots = Path.Combine(root, "snapshots");
        _tmp = Path.Combine(root, "tmp");
    }

    public string Root { get; }

    // ------------------------------------------------------------------ reading

    public IReadOnlyList<Snapshot> List()
    {
        if (!Directory.Exists(_snapshots)) return [];
        return Directory.EnumerateFiles(_snapshots, "*.json.gz")
            .Select(f => Snapshot.FromId(Path.GetFileName(f)[..^".json.gz".Length]))
            .OfType<Snapshot>().OrderBy(s => s.CreatedUtc).ToList();
    }

    public Manifest? Load(string id)
    {
        lock (_cache)
        {
            if (_cache.TryGetValue(id, out var m)) return m;
            var path = Path.Combine(_snapshots, id + ".json.gz");
            if (!File.Exists(path)) return null;
            using var gz = new GZipStream(File.OpenRead(path), CompressionMode.Decompress);
            m = JsonSerializer.Deserialize(gz, StoreJson.Default.Manifest);
            if (m is not null) { if (_cache.Count > 8) _cache.Clear(); _cache[id] = m; }
            return m;
        }
    }

    /// <summary>One folder level as it was in a save, or null when the folder wasn't there (or isn't protected).</summary>
    public IReadOnlyList<FolderEntry>? ListFolder(string id, string liveFolder)
    {
        if (Find(id, liveFolder) is not { } hit) return null;
        var (tree, rel) = hit;
        var exists = rel.Length == 0 || tree.Dirs.Contains(rel, StringComparer.OrdinalIgnoreCase);
        if (!exists) return null;
        var list = new List<FolderEntry>();
        foreach (var d in tree.Dirs)
            if (string.Equals(PathRules.ParentOf(d), rel, StringComparison.OrdinalIgnoreCase))
                list.Add(new FolderEntry(PathRules.NameOf(d), true, 0, default));
        foreach (var f in tree.Files)
            if (string.Equals(PathRules.ParentOf(f.Path), rel, StringComparison.OrdinalIgnoreCase))
                list.Add(new FolderEntry(PathRules.NameOf(f.Path), false, f.Size, f.MtimeUtc));
        return list;
    }

    /// <summary>The stored copy of a file as it was in a save (read-only), or null.</summary>
    public string? ContentOf(string id, string liveFile)
    {
        if (Find(id, liveFile) is not { } hit) return null;
        var rec = hit.Tree.Files.FirstOrDefault(f => string.Equals(f.Path, hit.Rel, StringComparison.OrdinalIgnoreCase));
        return rec is null ? null : ObjectPath(rec.Hash);
    }

    /// <summary>Writes a file or a whole folder, as it was in a save, to <paramref name="target"/> (which must not exist). Returns the number of files written.</summary>
    public int Restore(string id, string livePath, string target)
    {
        if (Find(id, livePath) is not { } hit) throw new FileNotFoundException("That item isn't in this save.", livePath);
        var (tree, rel) = hit;
        var single = tree.Files.FirstOrDefault(f => string.Equals(f.Path, rel, StringComparison.OrdinalIgnoreCase));
        if (single is not null) { WriteOut(single, target); return 1; }

        var isDir = rel.Length == 0 || tree.Dirs.Contains(rel, StringComparer.OrdinalIgnoreCase);
        if (!isDir) throw new FileNotFoundException("That item isn't in this save.", livePath);
        var prefix = rel.Length == 0 ? "" : rel + "/";
        Directory.CreateDirectory(target);
        foreach (var d in tree.Dirs.Where(d => d.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
            Directory.CreateDirectory(PathRules.Join(target, d[prefix.Length..]));
        var n = 0;
        foreach (var f in tree.Files.Where(f => f.Path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
        {
            WriteOut(f, PathRules.Join(target, f.Path[prefix.Length..]));
            n++;
        }
        return n;
    }

    /// <summary>Space taken by the stored contents (manifests are small and not counted).</summary>
    public long UsedBytes()
        => Directory.Exists(_objects) ? Directory.EnumerateFiles(_objects, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length) : 0;

    // ------------------------------------------------------------------ saving

    /// <summary>Saves the current state of <paramref name="folders"/>. Copies only new content. Skips files matching <paramref name="skipNames"/>,
    /// OneDrive files that are online-only (copying them would download them), and links to other places.</summary>
    public SaveResult Save(IEnumerable<string> folders, IEnumerable<string> skipNames, DateTime nowUtc, CancellationToken ct = default)
    {
        Directory.CreateDirectory(_objects); Directory.CreateDirectory(_snapshots); Directory.CreateDirectory(_tmp);
        var skip = skipNames.ToList();
        var previous = List().LastOrDefault() is { } last ? Load(last.Id) : null;
        var prevByFolder = previous?.Roots.ToDictionary(r => r.Folder, StringComparer.OrdinalIgnoreCase) ?? [];
        var roots = new List<RootTree>();
        var skipped = new List<string>();
        int copied = 0; long copiedBytes = 0;

        foreach (var folder in folders)
        {
            ct.ThrowIfCancellationRequested();
            if (!Directory.Exists(folder)) { if (prevByFolder.TryGetValue(folder, out var gone)) roots.Add(gone with { Files = [], Dirs = [] }); continue; }
            var prevFiles = prevByFolder.TryGetValue(folder, out var pt)
                ? pt.Files.ToDictionary(f => f.Path, StringComparer.OrdinalIgnoreCase) : new Dictionary<string, FileRecord>(StringComparer.OrdinalIgnoreCase);
            var files = new List<FileRecord>();
            var dirs = new List<string>();
            Walk(new DirectoryInfo(folder), "", files, dirs, prevFiles, skip, skipped, ref copied, ref copiedBytes, ct);
            files.Sort((a, b) => string.CompareOrdinal(a.Path, b.Path));
            dirs.Sort(StringComparer.Ordinal);
            roots.Add(new RootTree(folder, files, dirs));
        }

        var id = Snapshot.IdFor(nowUtc);
        if (previous is not null && SameContent(previous.Roots, roots)) return new SaveResult(null, 0, 0, skipped);
        if (previous is not null && string.CompareOrdinal(id, previous.Id) <= 0) id = Snapshot.IdFor(previous.CreatedUtc.AddSeconds(1));
        var manifest = new Manifest(id, Snapshot.FromId(id)!.CreatedUtc, roots);
        var tmp = Path.Combine(_tmp, id + ".json.gz");
        using (var gz = new GZipStream(File.Create(tmp), CompressionLevel.Optimal))
            JsonSerializer.Serialize(gz, manifest, StoreJson.Default.Manifest);
        File.Move(tmp, Path.Combine(_snapshots, id + ".json.gz"), overwrite: true);
        return new SaveResult(new Snapshot(id, manifest.CreatedUtc), copied, copiedBytes, skipped);
    }

    private void Walk(DirectoryInfo dir, string rel, List<FileRecord> files, List<string> dirs, Dictionary<string, FileRecord> prev,
        List<string> skip, List<string> skipped, ref int copied, ref long copiedBytes, CancellationToken ct)
    {
        IEnumerable<FileSystemInfo> items;
        try { items = dir.EnumerateFileSystemInfos("*", new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.System }).ToList(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { skipped.Add(dir.FullName); return; }

        foreach (var item in items)
        {
            ct.ThrowIfCancellationRequested();
            if (AppConfig.Matches(item.Name, skip)) continue;
            var childRel = rel.Length == 0 ? item.Name : rel + "/" + item.Name;
            if (item is DirectoryInfo sub)
            {
                if (sub.LinkTarget is not null) continue; // junctions and symlinks point elsewhere
                dirs.Add(childRel);
                Walk(sub, childRel, files, dirs, prev, skip, skipped, ref copied, ref copiedBytes, ct);
                continue;
            }
            var fi = (FileInfo)item;
            if ((fi.Attributes & (FileAttributes.Offline | RecallOnOpen | RecallOnDataAccess)) != 0)
            {
                if (prev.TryGetValue(childRel, out var keep)) files.Add(keep); // online-only now: keep what we had
                continue;
            }
            var mtime = fi.LastWriteTimeUtc;
            if (prev.TryGetValue(childRel, out var p) && p.Size == fi.Length && p.MtimeUtc == mtime && File.Exists(ObjectPath(p.Hash)))
            {
                files.Add(p);
                continue;
            }
            try
            {
                var (hash, isNew) = Store(fi.FullName);
                files.Add(new FileRecord(childRel, fi.Length, mtime, hash));
                if (isNew) { copied++; copiedBytes += fi.Length; }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                skipped.Add(fi.FullName);
                if (prev.TryGetValue(childRel, out var keep)) files.Add(keep);
            }
        }
    }

    /// <summary>Copies a file into objects while hashing it; drops the copy when that content is already stored.</summary>
    private (string Hash, bool IsNew) Store(string path)
    {
        var tmp = Path.Combine(_tmp, Guid.NewGuid().ToString("N"));
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        try
        {
            using (var src = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16, FileOptions.SequentialScan))
            using (var dst = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16))
            {
                var buf = new byte[1 << 16];
                int n;
                while ((n = src.Read(buf)) > 0) { sha.AppendData(buf, 0, n); dst.Write(buf, 0, n); }
            }
            var hash = Convert.ToHexStringLower(sha.GetHashAndReset());
            var final = ObjectPath(hash);
            if (File.Exists(final)) { File.Delete(tmp); return (hash, false); }
            Directory.CreateDirectory(Path.GetDirectoryName(final)!);
            File.Move(tmp, final);
            File.SetAttributes(final, FileAttributes.ReadOnly);
            return (hash, true);
        }
        catch
        {
            try { File.Delete(tmp); } catch (IOException) { }
            throw;
        }
    }

    // ------------------------------------------------------------------ deleting

    public void Delete(string id)
    {
        lock (_cache) _cache.Remove(id);
        File.Delete(Path.Combine(_snapshots, id + ".json.gz"));
    }

    /// <summary>Deletes stored contents no save uses any more. Returns the bytes freed.</summary>
    public long CollectGarbage()
    {
        if (!Directory.Exists(_objects)) return 0;
        var used = new HashSet<string>(StringComparer.Ordinal);
        foreach (var s in List())
            if (Load(s.Id) is { } m)
                foreach (var r in m.Roots) foreach (var f in r.Files) used.Add(f.Hash);
        long freed = 0;
        foreach (var f in Directory.EnumerateFiles(_objects, "*", SearchOption.AllDirectories).ToList())
        {
            if (used.Contains(Path.GetFileName(f))) continue;
            var info = new FileInfo(f);
            freed += info.Length;
            info.Attributes = FileAttributes.Normal;
            info.Delete();
        }
        if (Directory.Exists(_tmp)) foreach (var t in Directory.EnumerateFiles(_tmp)) { try { File.Delete(t); } catch (IOException) { } }
        return freed;
    }

    /// <summary>Thins saves by the policy, then deletes the oldest until history fits in <paramref name="maxBytes"/> (the newest always stays).</summary>
    public void Prune(RetentionPolicy policy, DateTime nowUtc, long maxBytes)
    {
        foreach (var s in Retention.ToDelete(List(), nowUtc, policy)) Delete(s.Id);
        CollectGarbage();
        for (var i = 0; i < 500 && maxBytes > 0 && UsedBytes() > maxBytes; i++)
        {
            if (DiskGuard.NextToDelete(List()) is not { } oldest) break;
            Delete(oldest.Id);
            CollectGarbage();
        }
    }

    // ------------------------------------------------------------------ helpers

    private string ObjectPath(string hash) => Path.Combine(_objects, hash[..2], hash);

    private (RootTree Tree, string Rel)? Find(string id, string livePath)
    {
        if (Load(id) is not { } m) return null;
        foreach (var r in m.Roots)
            if (PathRules.RelativeTo(r.Folder, livePath) is { } rel) return (r, rel);
        return null;
    }

    private void WriteOut(FileRecord f, string target)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Copy(ObjectPath(f.Hash), target, overwrite: false);
        File.SetAttributes(target, FileAttributes.Normal);
        File.SetLastWriteTimeUtc(target, f.MtimeUtc);
    }

    private static bool SameContent(List<RootTree> a, List<RootTree> b)
    {
        if (a.Count != b.Count) return false;
        for (var i = 0; i < a.Count; i++)
        {
            var x = a[i]; var y = b[i];
            if (!string.Equals(x.Folder, y.Folder, StringComparison.OrdinalIgnoreCase) || !x.Dirs.SequenceEqual(y.Dirs) || !x.Files.SequenceEqual(y.Files)) return false;
        }
        return true;
    }
}

[JsonSourceGenerationOptions(DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(Manifest))]
[JsonSerializable(typeof(AppConfig))]
[JsonSerializable(typeof(AgentState))]
internal partial class StoreJson : JsonSerializerContext;
