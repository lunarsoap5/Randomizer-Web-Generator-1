using RarcTools.GCRebuilder;

namespace RarcTools.Patching;

/// <summary>Non-owning asset operations on a disposable working ISO. Allocation is caller-owned.
/// Each file/archive commit is independent; discard the working image on any failure.</summary>
public sealed class AssetPatcher
{
    private readonly IIsoFileSystem iso;
    private readonly IsoPatcher patcher;
    private readonly int maxBytes;

    public AssetPatcher(
        IIsoFileSystem iso,
        int maxAssetBytes = 64 * 1024 * 1024,
        ArchiveCompressionPolicy? policy = null,
        GeneratorProfile? profile = null
    )
    {
        ArgumentNullException.ThrowIfNull(iso);
        if (maxAssetBytes <= 0)
            throw new ArgumentOutOfRangeException(nameof(maxAssetBytes));
        this.iso = iso;
        maxBytes = maxAssetBytes;
        patcher = new IsoPatcher(iso, maxAssetBytes, policy: policy, profile: profile);
    }

    public sealed record AssetResult(
        string Path,
        bool Added,
        bool Changed,
        long Offset,
        int Length
    );

    private static string PathOf(string path, bool empty = false)
    {
        ArgumentNullException.ThrowIfNull(path);
        path = path.Replace('\\', '/');
        if (empty && path.Length == 0)
            return path;
        if (path.Length > 4096)
            throw new ArgumentException("Invalid relative asset path: " + path);

        foreach (string part in path.Split('/'))
        {
            if (part.Length == 0 || part.Length > 255 || part is "." or "..")
                throw new ArgumentException("Invalid relative asset path: " + path);
            foreach (char character in part)
            {
                if (character == ':' || char.IsControl(character) || character > 255)
                    throw new ArgumentException("Invalid relative asset path: " + path);
            }
        }
        return path;
    }

    private static string Join(string a, string b)
    {
        return a.Length == 0 ? b : a + "/" + b;
    }

    private static string Parent(string p)
    {
        return p.Contains('/') ? p[..p.LastIndexOf('/')] : "";
    }

    private static void EnsureParents(string path, Func<string, bool> exists, Action<string> create)
    {
        string current = "";
        foreach (string part in Parent(path).Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            current = Join(current, part);
            if (!exists(current))
                create(current);
        }
    }

    private byte[] Checked(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (data.Length > maxBytes)
            throw new InvalidDataException("Asset exceeds size limit.");
        return data;
    }

    private byte[] ReadStream(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        using var output = new MemoryStream();
        byte[] buffer = new byte[81920];
        int n;
        while ((n = stream.Read(buffer, 0, buffer.Length)) != 0)
        {
            if (output.Length + n > maxBytes)
                throw new InvalidDataException("Asset exceeds size limit.");
            output.Write(buffer, 0, n);
        }
        return output.ToArray();
    }

    public AssetResult AddFile(string path, byte[] data, bool createParents = false)
    {
        return PutFile(path, data, false, createParents);
    }

    public AssetResult AddFile(string path, Stream data, bool createParents = false)
    {
        return AddFile(path, ReadStream(data), createParents);
    }

    public AssetResult PutFile(
        string path,
        Stream data,
        bool overwrite = true,
        bool createParents = false
    )
    {
        return PutFile(path, ReadStream(data), overwrite, createParents);
    }

    public AssetResult PutFile(
        string path,
        byte[] data,
        bool overwrite = true,
        bool createParents = false
    )
    {
        path = PathOf(path);
        Checked(data);
        if (iso.DirectoryExists(path))
            throw new IOException("Destination is a directory: " + path);
        if (iso.FileExists(path))
        {
            if (!overwrite)
                throw new IOException("Destination exists: " + path);
            var result = patcher.ReplaceFile(path, data);
            return new(path, false, result.Changed, result.Offset, result.Length);
        }
        if (createParents)
            EnsureParents(path, iso.DirectoryExists, iso.CreateDirectory);
        iso.AddFile(path, data);
        var f = iso.GetFile(path);
        return new(path, true, true, f.Offset, f.Length);
    }

    public AssetResult CopyFile(
        string source,
        string destination,
        bool overwrite = false,
        bool createParents = false
    )
    {
        return PutFile(destination, patcher.ReadFile(PathOf(source)), overwrite, createParents);
    }

    public void RemoveFile(string path)
    {
        iso.RemoveFile(PathOf(path));
    }

    public void MoveFile(string source, string destination)
    {
        iso.MoveFile(PathOf(source), PathOf(destination));
    }

    public IsoPatcher.PatchResult PutArchiveMember(
        string archivePath,
        string memberPath,
        byte[] data,
        bool overwrite = true,
        bool createParents = false,
        byte flags = 0x11
    )
    {
        void EditArchive(RarcArchive archive)
        {
            PutMember(archive, memberPath, Checked(data), overwrite, createParents, flags);
        }
        return patcher.ModifyArchive(PathOf(archivePath), EditArchive);
    }

    public IsoPatcher.PatchResult PutArchiveMember(
        string archivePath,
        string memberPath,
        Stream data,
        bool overwrite = true,
        bool createParents = false,
        byte flags = 0x11
    )
    {
        return PutArchiveMember(
            archivePath,
            memberPath,
            ReadStream(data),
            overwrite,
            createParents,
            flags
        );
    }

    public IsoPatcher.PatchResult AddArchiveMember(
        string archivePath,
        string memberPath,
        byte[] data,
        bool createParents = false,
        byte flags = 0x11
    )
    {
        return PutArchiveMember(archivePath, memberPath, data, false, createParents, flags);
    }

    private static void PutMember(
        RarcArchive a,
        string path,
        byte[] data,
        bool overwrite,
        bool createParents,
        byte flags
    )
    {
        path = PathOf(path);
        if (a.FileExists(path))
        {
            if (!overwrite)
                throw new IOException("Member exists: " + path);
            a.ReplaceFile(path, data);
            return;
        }
        if (createParents)
            EnsureParents(path, a.DirectoryExists, a.CreateDirectory);
        a.AddFile(path, data, flags);
    }

    public IsoPatcher.PatchResult RemoveArchiveMember(string archivePath, string memberPath)
    {
        void EditArchive(RarcArchive archive)
        {
            archive.RemoveFile(PathOf(memberPath));
        }
        return patcher.ModifyArchive(PathOf(archivePath), EditArchive);
    }

    public IsoPatcher.PatchResult MoveArchiveMember(
        string archivePath,
        string source,
        string destination
    )
    {
        void EditArchive(RarcArchive archive)
        {
            archive.MoveFile(PathOf(source), PathOf(destination));
        }
        return patcher.ModifyArchive(PathOf(archivePath), EditArchive);
    }

    public IsoPatcher.PatchResult CopyArchiveMember(
        string archivePath,
        string source,
        string destination,
        bool overwrite = false,
        bool createParents = false
    )
    {
        void EditArchive(RarcArchive archive)
        {
            source = PathOf(source);
            var file = archive.GetFile(source);
            PutMember(
                archive,
                destination,
                Checked(archive.ExtractFile(source)),
                overwrite,
                createParents,
                file.Entry.Flags
            );
        }
        return patcher.ModifyArchive(PathOf(archivePath), EditArchive);
    }

    public IReadOnlyList<AssetResult> ApplyVanillaCopies()
    {
        return new[]
        {
            CopyFile("res/Object/O_gD_mem2.arc", "res/Object/O_gD_mem3.arc", true),
            CopyFile("res/Object/O_gD_CROD.arc", "res/Object/O_gD_CROD1.arc", true),
        };
    }

    private sealed record ManifestEntry(string? Archive, string Destination, string Name);

    private static List<ManifestEntry> ResolveManifest(IEnumerable<AssetPatch> manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        var result = new List<ManifestEntry>();
        foreach (var group in manifest)
        {
            string dir = PathOf(
                group.Directory ?? throw new InvalidDataException("Missing Directory."),
                true
            );
            var parts = dir.Split('/');
            int arc = Array.FindIndex(parts, x =>
                x.EndsWith(".arc", StringComparison.OrdinalIgnoreCase)
            );
            string? archive = arc < 0 ? null : string.Join("/", parts.Take(arc + 1));
            // Legacy code truncates Directory at .arc and uses Subdirectory inside it.
            foreach (var file in group.Files ?? throw new InvalidDataException("Missing Files."))
            {
                string name = PathOf(
                    file.FileName ?? throw new InvalidDataException("Missing FileName.")
                );
                if (name.Contains('/'))
                    throw new InvalidDataException("Expected a flat asset filename: " + name);
                string destination =
                    archive == null
                        ? Join(dir, name)
                        : Join(PathOf(file.Subdirectory ?? "", true), name);
                result.Add(new(archive, destination, name));
            }
        }
        return result;
    }

    /// <summary>Legacy manifest copies overwrite destinations regardless of Operation. Asset loader receives flat filenames.
    /// Prepares each contiguous archive group before committing it; not a multi-file transaction.
    /// Optional observers receive the resolved target and operation count before and after each commit.
    /// Observers must not mutate the image. Existing report callback behavior is retained.</summary>
    public void ApplyManifest(
        IEnumerable<AssetPatch> manifest,
        Func<string, byte[]> loadAsset,
        Action<string>? report = null,
        Action<AssetResult, int, GameCubeIso.IsoFile?>? onCommit = null,
        Action<string, int>? onStart = null
    )
    {
        ArgumentNullException.ThrowIfNull(loadAsset);
        var entries = ResolveManifest(manifest);
        for (int i = 0; i < entries.Count; )
        {
            var e = entries[i];
            if (e.Archive == null)
            {
                var before = iso.FileExists(e.Destination) ? iso.GetFile(e.Destination) : null;
                onStart?.Invoke(e.Destination, 1);
                var added = PutFile(e.Destination, Checked(loadAsset(e.Name)), true, true);
                onCommit?.Invoke(added, 1, before);
                report?.Invoke(e.Destination);
                i++;
                continue;
            }
            int end = i + 1;
            while (end < entries.Count && entries[end].Archive == e.Archive)
                end++;
            var group = entries.GetRange(i, end - i);
            var old = iso.GetFile(e.Archive);
            onStart?.Invoke(e.Archive, group.Count);
            var result = patcher.ModifyArchive(e.Archive, a =>
            {
                foreach (var item in group)
                    PutMember(
                        a,
                        item.Destination,
                        Checked(loadAsset(item.Name)),
                        true,
                        false,
                        0x11
                    );
            });
            onCommit?.Invoke(
                new AssetResult(result.Path, false, result.Changed, result.Offset, result.Length),
                group.Count,
                old
            );
            report?.Invoke(
                $"{result.Path}: {group.Count} assets; {result.OriginalLength} -> {result.Length}"
            );
            i = end;
        }
    }

    public void Flush()
    {
        iso.Flush();
    }
}
