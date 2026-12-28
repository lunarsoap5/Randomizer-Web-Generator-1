using System.Diagnostics;
using System.Text.Json;
using RarcTools.GCRebuilder;

namespace RarcTools.Patching;

/// <summary>Non-owning, synchronous helpers for a single working ISO.
/// Not thread-safe. Callbacks must not modify the underlying ISO directly.
/// A callback or serialization failure occurs before the ISO write; an I/O
/// failure during commit requires discarding the working image.</summary>
public sealed class IsoPatcher
{
    public sealed record PatchResult(
        string Path,
        bool Changed,
        long OriginalOffset,
        int OriginalLength,
        long Offset,
        int Length
    )
    {
        public bool HasPhysicalOffsets { get; init; } = true;
        public bool Relocated
        {
            get { return HasPhysicalOffsets && OriginalOffset != Offset; }
        }
    }

    private readonly IIsoFileSystem iso;
    private readonly int maxAssetBytes;
    private readonly int maxArchiveBytes;
    private bool active;
    private readonly ArchiveCompressionPolicy? policy;
    private readonly GeneratorProfile? profile;

    public IsoPatcher(
        IIsoFileSystem iso,
        int maxAssetBytes = 64 * 1024 * 1024,
        int maxArchiveBytes = RarcArchive.DefaultMaxArchiveSize,
        ArchiveCompressionPolicy? policy = null,
        GeneratorProfile? profile = null
    )
    {
        ArgumentNullException.ThrowIfNull(iso);
        if (maxAssetBytes <= 0)
            throw new ArgumentOutOfRangeException(nameof(maxAssetBytes));
        if (maxArchiveBytes <= 0)
            throw new ArgumentOutOfRangeException(nameof(maxArchiveBytes));
        this.iso = iso;
        this.maxAssetBytes = maxAssetBytes;
        this.maxArchiveBytes = maxArchiveBytes;
        this.policy = policy;
        this.profile = profile;
    }

    public byte[] ReadFile(string path)
    {
        return iso.ExtractFile(path, maxAssetBytes);
    }

    public byte[] ReadArchiveMember(string archivePath, string memberPath)
    {
        return new RarcArchive(ReadFile(archivePath), maxArchiveBytes).ExtractFile(memberPath);
    }

    /// <summary>Transform an ISO file. The callback owns its input array and may edit it in place.</summary>
    public PatchResult ModifyFile(
        string path,
        Func<byte[], byte[]> transform,
        int alignment = GameCubeIso.DefaultFileAlignment
    )
    {
        ArgumentNullException.ThrowIfNull(transform);
        return Edit(path, alignment, original =>
            transform((byte[])original.Clone())
            ?? throw new InvalidOperationException("File transform returned null.")
        );
    }

    /// <summary>Replace an existing ISO file, skipping identical bytes.</summary>
    public PatchResult ReplaceFile(
        string path,
        byte[] replacement,
        int alignment = GameCubeIso.DefaultFileAlignment
    )
    {
        ArgumentNullException.ThrowIfNull(replacement);
        return Edit(path, alignment, _ => replacement);
    }

    /// <summary>Apply multiple edits to one archive, serialize once, and commit at most once.
    /// Preserve mode skips untouched archives, including any original external padding.</summary>
    public PatchResult ModifyArchive(
        string path,
        Action<RarcArchive> modify,
        RarcCompression compression = RarcCompression.Preserve,
        int alignment = GameCubeIso.DefaultFileAlignment
    )
    {
        ArgumentNullException.ThrowIfNull(modify);
        if (
            compression
            is not (RarcCompression.Preserve or RarcCompression.None or RarcCompression.Yaz0)
        )
            throw new ArgumentOutOfRangeException(nameof(compression));
        return Edit(path, alignment, original =>
        {
            string canonical = iso.GetFile(path).Path;
            RarcArchive archive;
            using (profile?.Time("Archive parse / decode", canonical))
                archive = new RarcArchive(original, maxArchiveBytes);
            using (profile?.Time("Archive edit / validation", canonical))
                modify(archive);
            if (policy != null && !archive.IsModified)
            {
                profile?.Archive(canonical, "unchanged", original.Length, original.Length);
                return original;
            }
            var selected = policy?.Resolve(canonical, compression) ?? compression;
            bool sameFormat =
                selected == RarcCompression.Preserve
                || (selected == RarcCompression.Yaz0) == archive.IsCompressed;
            if (!archive.IsModified && sameFormat)
                return original;
            bool encode =
                selected == RarcCompression.Yaz0
                || (selected == RarcCompression.Preserve && archive.IsCompressed);
            byte[] result;
            using (profile?.Time(encode ? "Yaz0 encode" : "Raw archive export", canonical))
                result = archive.ToArray(selected);
            profile?.Archive(canonical, encode ? "Yaz0" : "Raw", original.Length, result.Length);
            return result;
        });
    }

    /// <summary>Transform one raw member; outer Yaz0 is handled automatically.
    /// Member-level compression flags are not interpreted.</summary>
    public PatchResult ModifyArchiveMember(
        string archivePath,
        string memberPath,
        Func<byte[], byte[]> transform,
        RarcCompression compression = RarcCompression.Preserve,
        int alignment = GameCubeIso.DefaultFileAlignment
    )
    {
        ArgumentNullException.ThrowIfNull(transform);
        return ModifyArchive(
            archivePath,
            archive =>
            {
                byte[] result = transform(archive.ExtractFile(memberPath))
                    ?? throw new InvalidOperationException("Member transform returned null.");
                archive.ReplaceFile(memberPath, result);
            },
            compression,
            alignment
        );
    }

    private PatchResult Edit(string path, int alignment, Func<byte[], byte[]> prepare)
    {
        if (active)
            throw new InvalidOperationException(
                "Nested edits on the same patcher are not supported."
            );
        if (alignment <= 0 || (alignment & (alignment - 1)) != 0)
            throw new ArgumentOutOfRangeException(nameof(alignment));
        active = true;
        try
        {
            var before = iso.GetFile(path);
            byte[] original = iso.ExtractFile(path, maxAssetBytes);
            byte[] replacement = prepare(original);
            if (replacement.Length > maxAssetBytes)
                throw new InvalidOperationException("Replacement exceeds ISO asset size limit.");
            if (original.AsSpan().SequenceEqual(replacement))
                return new PatchResult(
                    before.Path,
                    false,
                    before.Offset,
                    before.Length,
                    before.Offset,
                    before.Length
                )
                {
                    HasPhysicalOffsets = iso.HasPhysicalOffsets,
                };
            using (profile?.Time("ISO commit", before.Path))
                iso.ReplaceFile(path, replacement, alignment);
            var after = iso.GetFile(path);
            return new PatchResult(
                before.Path,
                true,
                before.Offset,
                before.Length,
                after.Offset,
                after.Length
            )
            {
                HasPhysicalOffsets = iso.HasPhysicalOffsets,
            };
        }
        finally
        {
            active = false;
        }
    }

    /// <summary>Flush the working ISO explicitly at a caller-selected checkpoint.</summary>
    public void Flush()
    {
        if (active)
            throw new InvalidOperationException("Cannot flush during an edit callback.");
        iso.Flush();
    }
}

/// <summary>Policy for edited outer RARC archives only. Whole-file assets and copies retain supplied bytes.</summary>
public enum ArchiveCompressionMode
{
    Preserve,
    None,
    RequiredOnly,
}

public sealed class ArchiveCompressionPolicy
{
    private readonly Dictionary<string, RarcCompression> rules = new(StringComparer.Ordinal);
    public ArchiveCompressionMode Mode { get; }

    public ArchiveCompressionPolicy(
        ArchiveCompressionMode mode = ArchiveCompressionMode.None,
        IEnumerable<KeyValuePair<string, RarcCompression>>? exceptions = null
    )
    {
        if (!Enum.IsDefined(mode))
            throw new ArgumentOutOfRangeException(nameof(mode));
        Mode = mode;
        if (mode == ArchiveCompressionMode.RequiredOnly && exceptions == null)
            throw new ArgumentException(
                "RequiredOnly requires an explicitly supplied rules list (which may be empty)."
            );
        if (exceptions != null)
            foreach (var e in exceptions)
            {
                string path = e.Key.Replace('\\', '/');
                if (
                    !path.EndsWith(".arc", StringComparison.OrdinalIgnoreCase)
                    || path.Split('/')
                        .Any(x =>
                            x.Length == 0
                            || x is "." or ".."
                            || x.Any(c => char.IsControl(c) || c is ':' or '*' or '?')
                        )
                )
                    throw new ArgumentException("Invalid exact archive rule path: " + path);
                if (!Enum.IsDefined(e.Value) || !rules.TryAdd(path, e.Value))
                    throw new ArgumentException("Invalid or duplicate archive rule: " + path);
            }
    }

    public RarcCompression Resolve(
        string canonicalPath,
        RarcCompression requested = RarcCompression.Preserve
    )
    {
        if (rules.TryGetValue(canonicalPath, out var value))
            return value;
        if (requested != RarcCompression.Preserve)
            return requested;
        return Mode == ArchiveCompressionMode.Preserve
            ? RarcCompression.Preserve
            : RarcCompression.None;
    }

    public IReadOnlyList<string> RulePaths
    {
        get { return rules.Keys.ToArray(); }
    }

    public static ArchiveCompressionPolicy Parse(ArchiveCompressionMode mode, string json)
    {
        using var doc = JsonDocument.Parse(
            json,
            new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
            }
        );
        if (doc.RootElement.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException(
                "Compression rules must be a JSONC object mapping exact archive paths to Preserve, None or Yaz0."
            );
        var entries = new List<KeyValuePair<string, RarcCompression>>();
        foreach (var e in doc.RootElement.EnumerateObject())
        {
            if (
                e.Value.ValueKind != JsonValueKind.String
                || !Enum.GetNames<RarcCompression>()
                    .Contains(e.Value.GetString(), StringComparer.OrdinalIgnoreCase)
            )
                throw new InvalidDataException("Invalid compression rule for " + e.Name);
            entries.Add(new(e.Name, Enum.Parse<RarcCompression>(e.Value.GetString()!, true)));
        }
        return new(mode, entries);
    }
}

/// <summary>Optional synchronous per-run profiling. Inclusive scopes can overlap; do not sum all rows.</summary>
public sealed class GeneratorProfile
{
    public sealed record Timing(string Category, string Target, TimeSpan Elapsed);

    public sealed record ArchiveWrite(string Path, string Format, int Before, int After);

    private readonly List<Timing> timings = new();
    private readonly List<ArchiveWrite> archives = new();
    private readonly long started = Stopwatch.GetTimestamp(),
        allocated = GC.GetTotalAllocatedBytes(false);
    private readonly int[] gc = Enumerable
        .Range(0, GC.MaxGeneration + 1)
        .Select(GC.CollectionCount)
        .ToArray();
    public IReadOnlyList<Timing> Timings
    {
        get { return timings.AsReadOnly(); }
    }
    public IReadOnlyList<ArchiveWrite> Archives
    {
        get { return archives.AsReadOnly(); }
    }

    public IDisposable Time(string category, string target = "")
    {
        return new Scope(this, category, target);
    }

    public void Record(string category, string target, TimeSpan elapsed)
    {
        timings.Add(new(category, target, elapsed));
    }

    internal void Archive(string path, string format, int before, int after)
    {
        archives.Add(new(path, format, before, after));
    }

    private sealed class Scope(GeneratorProfile owner, string category, string target) : IDisposable
    {
        private readonly long start = Stopwatch.GetTimestamp();
        private bool done;

        public void Dispose()
        {
            if (!done)
            {
                done = true;
                owner.Record(category, target, Stopwatch.GetElapsedTime(start));
            }
        }
    }

    public void Print(TextWriter writer)
    {
        writer.WriteLine(
            $"Profile wall time: {Stopwatch.GetElapsedTime(started).TotalSeconds:F3}s; process-wide allocated bytes delta: {GC.GetTotalAllocatedBytes(false) - allocated:N0}; GC collections: {string.Join(", ", gc.Select((n, i) => $"gen{i}={GC.CollectionCount(i) - n}"))}"
        );
        writer.WriteLine(
            $"Yaz0 encode calls: {timings.Count(t => t.Category == "Yaz0 encode")}; elapsed: {timings.Where(t => t.Category == "Yaz0 encode").Sum(t => t.Elapsed.TotalSeconds):F3}s"
        );
        writer.WriteLine("Inclusive timings (nested rows overlap):");
        foreach (
            var g in timings
                .GroupBy(t => t.Category)
                .OrderByDescending(g => g.Sum(t => t.Elapsed.TotalMilliseconds))
        )
            writer.WriteLine(
                $"  {g.Key}: {g.Sum(t => t.Elapsed.TotalSeconds):F3}s ({g.Count()} calls)"
            );
        foreach (var g in archives.GroupBy(a => a.Format))
            writer.WriteLine(
                $"  Archive {g.Key}: {g.Count()} visits, {g.Sum(a => (long)a.Before):N0} -> {g.Sum(a => (long)a.After):N0} stored bytes (includes repeated visits)"
            );
        writer.WriteLine("Slowest archive operations:");
        foreach (
            var g in timings
                .Where(t =>
                    t.Category
                        is "Archive parse / decode"
                            or "Archive edit / validation"
                            or "Yaz0 encode"
                            or "Raw archive export"
                )
                .GroupBy(t => t.Target)
                .OrderByDescending(g => g.Sum(t => t.Elapsed.TotalSeconds))
                .Take(15)
        )
            writer.WriteLine(
                $"  {g.Key}: {g.Sum(t => t.Elapsed.TotalSeconds):F3}s (encode {g.Where(t => t.Category == "Yaz0 encode").Sum(t => t.Elapsed.TotalSeconds):F3}s)"
            );
    }
}
