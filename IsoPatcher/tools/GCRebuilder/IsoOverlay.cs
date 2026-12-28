using System.Buffers.Binary;
using System.Diagnostics;
using System.Text;

namespace RarcTools.GCRebuilder;

/// <summary>
/// A copy-on-write view of a standard GameCube filesystem. Unchanged files reference
/// the read-only source; writes append to a separate caller-provided scratch stream.
/// Not thread-safe. Scratch is disposable, not a persistent journal. No raw-sector
/// edits are supported. Discard scratch and output after an I/O failure.
/// </summary>
public sealed class IsoOverlay : IIsoFileSystem, IDisposable
{
    private readonly Stream source,
        scratch;
    private readonly GameCubeIso original;
    private readonly bool leaveOpen;
    private readonly List<string> order = new();
    private readonly HashSet<string> directories = new(StringComparer.Ordinal) { "" };

    private sealed record Content(
        long Position,
        int Length,
        bool Staged,
        int Alignment,
        long SortOffset
    );

    private readonly Dictionary<string, Content> files = new(StringComparer.Ordinal);
    private readonly long prefixLength;
    private bool disposed,
        rebuilding;
    private GameCubeIso.TreePlan? cachedTree;

    private void InvalidateTree()
    {
        cachedTree = null;
    }

    public bool HasPhysicalOffsets
    {
        get { return false; }
    }
    public string GameId { get; private set; }
    public long FstOffset
    {
        get
        {
            Open();
            return original.FstOffset;
        }
    } // source offset, not final location
    public long FstLength
    {
        get { return Tree().Bytes.Length; }
    }
    public long FstCapacity
    {
        get { return Math.Max(original.FstCapacity, FstLength); }
    }
    public long ScratchBytes
    {
        get
        {
            Open();
            return scratch.Length;
        }
    }
    public long StagedBytes
    {
        get
        {
            Open();
            return files.Values.Where(f => f.Staged).Sum(f => (long)f.Length);
        }
    }
    public int StagedFiles
    {
        get
        {
            Open();
            return files.Values.Count(f => f.Staged);
        }
    }

    public IsoOverlay(Stream source, Stream scratch, bool leaveOpen = false)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(scratch);
        if (
            ReferenceEquals(source, scratch)
            || !source.CanRead
            || !source.CanSeek
            || !scratch.CanRead
            || !scratch.CanWrite
            || !scratch.CanSeek
            || scratch.Length != 0
        )
            throw new ArgumentException(
                "Use a readable seekable source and separate empty readable/writable seekable scratch stream."
            );
        this.source = source;
        this.scratch = scratch;
        this.leaveOpen = leaveOpen;
        original = new GameCubeIso(source, true);
        GameId = original.GameId;
        var snapshot = original.SnapshotTree();
        long firstFile = original
            .GetFiles()
            .Where(f => f.Length > 0)
            .Select(f => f.Offset)
            .DefaultIfEmpty(source.Length)
            .Min();
        prefixLength = Math.Min(firstFile, original.FstOffset);
        if (prefixLength < original.ProtectedSystemEnd)
            throw new InvalidDataException(
                "Rebuild requires boot/apploader/DOL to precede the FST and nonempty files."
            );
        foreach (var f in original.GetFiles())
            if (
                f.Length > 0
                && f.Offset < original.FstOffset + original.FstCapacity
                && original.FstOffset < f.Offset + f.Length
            )
                throw new InvalidDataException(
                    "Indexed file overlaps reserved FST capacity: " + f.Path
                );
        // Preserve original physical order and at least original alignment up to 32 KiB.
        // Identical or partially overlapping source extents can be read independently;
        // rebuilt extents are independent (possible increased size).
        foreach (var e in snapshot)
        {
            order.Add(e.Path);
            if (e.File is GameCubeIso.IsoFile f)
                files.Add(
                    e.Path,
                    new(f.Offset, f.Length, false, SourceAlignment(f.Offset), f.Offset)
                );
            else
                directories.Add(e.Path);
        }
    }

    private static int SourceAlignment(long offset)
    {
        int a = 4;
        while (offset > 0 && a < 0x8000 && offset % (a * 2L) == 0)
            a *= 2;
        return a;
    }

    private static void CheckAlignment(int alignment)
    {
        if (alignment <= 0 || (alignment & (alignment - 1)) != 0)
            throw new ArgumentOutOfRangeException(nameof(alignment));
    }

    private static long Align(long offset, int alignment)
    {
        return checked((offset + alignment - 1L) & ~(alignment - 1L));
    }

    private void Open()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
    }

    private void Mutable()
    {
        Open();
        if (rebuilding)
            throw new InvalidOperationException("Cannot change the overlay during rebuild.");
    }

    private static string PathOf(string path)
    {
        return GameCubeIso.ValidateTreePath(path);
    }

    private void NewPath(string path)
    {
        if (files.ContainsKey(path) || directories.Contains(path))
            throw new IOException("Entry already exists: " + path);
        if (!directories.Contains(GameCubeIso.ParentPath(path)))
            throw new DirectoryNotFoundException(GameCubeIso.ParentPath(path));
    }

    private Content Find(string path)
    {
        return files.TryGetValue(path, out var f)
            ? f
            : throw new FileNotFoundException("File not present in overlay.", path);
    }

    // Negative scratch tokens prevent accidental interpretation as disc positions.
    private static long Token(Content f)
    {
        return f.Staged ? checked(-1 - f.Position) : f.Position;
    }

    private GameCubeIso.TreePlan Tree(IReadOnlyDictionary<string, long>? positions = null)
    {
        Open();
        if (positions == null && cachedTree != null)
            return cachedTree;
        var tree = GameCubeIso.BuildTree(
            order
                .Select(p => new GameCubeIso.TreeEntry(
                    p,
                    files.TryGetValue(p, out var f)
                        ? new GameCubeIso.IsoFile(
                            p,
                            positions == null ? 0 : positions[p],
                            f.Length,
                            0
                        )
                        : null
                ))
                .ToList()
        );
        if (positions == null)
            cachedTree = tree;
        return tree;
    }

    public IReadOnlyList<GameCubeIso.IsoFile> GetFiles()
    {
        return Tree()
            .Entries.Where(e => e.File != null)
            .Select(e =>
                (e.File ?? throw new InvalidOperationException("Missing file entry.")) with
                {
                    Offset = Token(files[e.Path]),
                }
            )
            .ToArray();
    }

    public IReadOnlyList<string> GetDirectories()
    {
        return Tree().Entries.Where(e => e.File == null).Select(e => e.Path).ToArray();
    }

    public bool FileExists(string path)
    {
        Open();
        return files.ContainsKey(GameCubeIso.Normalize(path));
    }

    public bool DirectoryExists(string path)
    {
        Open();
        return directories.Contains(path == "" || path == "/" ? "" : PathOf(path));
    }

    public GameCubeIso.IsoFile GetFile(string path)
    {
        Open();
        path = GameCubeIso.Normalize(path);
        var f = Find(path);
        // Exact current FST entry index, independent of scratch placement.
        var entry = Tree().Entries.First(e => e.Path == path).File!;
        return entry with { Offset = Token(f) };
    }

    public void SetGameId(string gameId)
    {
        Mutable();
        ArgumentNullException.ThrowIfNull(gameId);
        if (gameId.Length != 6 || gameId.Any(c => !(c is >= 'A' and <= 'Z' or >= '0' and <= '9')))
            throw new ArgumentException(
                "Expected six uppercase ASCII letters or digits.",
                nameof(gameId)
            );
        GameId = gameId;
    }

    public void SetMakerCode(string makerCode)
    {
        Mutable();
        ArgumentNullException.ThrowIfNull(makerCode);
        if (makerCode.Length != 2)
            throw new ArgumentException("Expected two characters.", nameof(makerCode));
        SetGameId(GameId[..4] + makerCode);
    }

    private Stream Input(Content f)
    {
        return f.Staged ? scratch : source;
    }

    public byte[] ExtractFile(string path, int maxBytes = 64 * 1024 * 1024)
    {
        Open();
        var f = Find(GameCubeIso.Normalize(path));
        if (maxBytes < 0 || f.Length > maxBytes)
            throw new InvalidOperationException(
                "Asset exceeds extraction limit; use CopyFileTo instead."
            );
        var b = new byte[f.Length];
        var input = Input(f);
        input.Position = f.Position;
        input.ReadExactly(b);
        return b;
    }

    public void CopyFileTo(string path, Stream destination)
    {
        Open();
        ArgumentNullException.ThrowIfNull(destination);
        if (
            ReferenceEquals(destination, source)
            || ReferenceEquals(destination, scratch)
            || !destination.CanWrite
        )
            throw new ArgumentException("Use a separate writable destination.");
        var f = Find(GameCubeIso.Normalize(path));
        CopyRange(Input(f), f.Position, f.Length, destination, new byte[128 * 1024]);
    }

    private Content Append(ReadOnlySpan<byte> data, int alignment, long sortOffset)
    {
        // A single append is published only after all bytes have been written.
        long offset = scratch.Length;
        scratch.Position = offset;
        scratch.Write(data);
        // Empty files need distinct storage tokens too; reserve one scratch byte.
        if (data.IsEmpty)
            scratch.WriteByte(0);
        return new(offset, data.Length, true, alignment, sortOffset);
    }

    public void ReplaceFile(
        string path,
        ReadOnlySpan<byte> data,
        int alignment = GameCubeIso.DefaultFileAlignment
    )
    {
        Mutable();
        CheckAlignment(alignment);
        path = GameCubeIso.Normalize(path);
        var old = Find(path);
        files[path] = Append(data, Math.Max(old.Alignment, alignment), old.SortOffset);
        if (old.Length != data.Length)
            InvalidateTree();
    }

    public void AddFile(
        string path,
        ReadOnlySpan<byte> data,
        int alignment = GameCubeIso.DefaultFileAlignment
    )
    {
        Mutable();
        CheckAlignment(alignment);
        path = PathOf(path);
        NewPath(path);
        var f = Append(data, alignment, long.MaxValue);
        files.Add(path, f);
        order.Add(path);
        InvalidateTree();
    }

    public void CreateDirectory(string path)
    {
        Mutable();
        path = PathOf(path);
        NewPath(path);
        directories.Add(path);
        order.Add(path);
        InvalidateTree();
    }

    public void RemoveDirectory(string path)
    {
        Mutable();
        path = PathOf(path);
        if (!directories.Contains(path))
            throw new DirectoryNotFoundException(path);
        if (order.Any(p => p.StartsWith(path + "/", StringComparison.Ordinal)))
            throw new InvalidOperationException("Directory is not empty.");
        directories.Remove(path);
        order.Remove(path);
        InvalidateTree();
    }

    public void RemoveFile(string path)
    {
        Mutable();
        path = PathOf(path);
        _ = Find(path);
        files.Remove(path);
        order.Remove(path);
        InvalidateTree();
    }

    public void MoveFile(string sourcePath, string destinationPath)
    {
        Mutable();
        sourcePath = PathOf(sourcePath);
        destinationPath = PathOf(destinationPath);
        var f = Find(sourcePath);
        if (sourcePath == destinationPath)
            return;
        NewPath(destinationPath);
        files.Remove(sourcePath);
        files.Add(destinationPath, f);
        order[order.IndexOf(sourcePath)] = destinationPath;
        InvalidateTree();
    }

    /// <summary>True only when the path still references its original source extent.</summary>
    public bool IsUnchangedSourceFile(string path)
    {
        Open();
        path = GameCubeIso.Normalize(path);
        if (!files.TryGetValue(path, out var f) || f.Staged || !original.FileExists(path))
            return false;
        var before = original.GetFile(path);
        return f.Position == before.Offset && f.Length == before.Length;
    }

    public IReadOnlyList<GameCubeIso.FreeRange> GetVerifiedFreeSpace()
    {
        Open();
        return Array.Empty<GameCubeIso.FreeRange>();
    }

    public void Flush()
    {
        Open();
        scratch.Flush();
    }

    public sealed record RebuildResult(
        long Capacity,
        long FstOffset,
        long FstLength,
        long FstCapacity,
        long SystemPrefixLength,
        long DataStart,
        long DataEnd,
        long FileBytes,
        int FileCount,
        int DirectoryCount,
        int StagedFiles,
        long StagedBytes,
        long ScratchBytes,
        int MovedOriginalFiles
    )
    {
        public long TailPadding
        {
            get { return Capacity - DataEnd; }
        }
    }

    /// <summary>Plan the entire final layout before writing. Output must be a distinct empty
    /// seekable readable/writable stream. Writes explicit zeros for all gaps and tail padding.
    /// The caller certifies that the title and executable can tolerate moving FST files and
    /// discarding unindexed regions outside the preserved boot prefix.</summary>
    public RebuildResult Rebuild(
        Stream output,
        long capacity = GameCubeIso.FullDiscSize,
        bool audit = true,
        Action<int, int, string>? progress = null,
        Action<string, TimeSpan>? timing = null
    )
    {
        Mutable();
        rebuilding = true;
        try
        {
            return RebuildCore(output, capacity, audit, progress, timing);
        }
        finally
        {
            rebuilding = false;
        }
    }

    private RebuildResult RebuildCore(
        Stream output,
        long capacity,
        bool audit,
        Action<int, int, string>? progress,
        Action<string, TimeSpan>? timing
    )
    {
        ArgumentNullException.ThrowIfNull(output);
        if (
            ReferenceEquals(output, source)
            || ReferenceEquals(output, scratch)
            || !output.CanRead
            || !output.CanWrite
            || !output.CanSeek
            || output.Length != 0
        )
            throw new ArgumentException(
                "Rebuild needs a distinct empty readable/writable seekable output stream."
            );
        if (capacity < 0x2440 || capacity > GameCubeIso.FullDiscSize)
            throw new ArgumentOutOfRangeException(nameof(capacity));
        long started = Stopwatch.GetTimestamp();
        var tree = Tree();
        long fstOffset = Align(prefixLength, 32),
            fstCapacity = Math.Max(original.FstCapacity, tree.Bytes.Length);
        long cursor = Align(checked(fstOffset + fstCapacity), GameCubeIso.DefaultFileAlignment);
        long dataStart = cursor;
        var positions = new Dictionary<string, long>(StringComparer.Ordinal);
        // FST order is maintained separately from physical order. Stable OrderBy keeps
        // insertion order for new files; old files follow their original disc positions.
        var physical = tree
            .Entries.Where(e => e.File != null)
            .Select(e => e.Path)
            .OrderBy(p => files[p].SortOffset)
            .ToArray();
        foreach (string p in physical)
        {
            var f = files[p];
            cursor = Align(cursor, f.Alignment);
            positions.Add(p, cursor);
            cursor = checked(cursor + f.Length);
            if (cursor > capacity)
                throw new InvalidOperationException(
                    $"Rebuilt image exceeds capacity at {p}: need at least {cursor:N0} bytes, capacity {capacity:N0}."
                );
        }
        if (cursor > capacity)
            throw new InvalidOperationException("System data and FST exceed output capacity.");
        if (physical.Length != 0)
            dataStart = positions[physical[0]];
        var final = Tree(positions); // all FST offsets validated before the first output write
        if (final.Bytes.Length != tree.Bytes.Length)
            throw new InvalidOperationException("FST layout changed during planning.");
        var result = new RebuildResult(
            capacity,
            fstOffset,
            final.Bytes.Length,
            fstCapacity,
            prefixLength,
            dataStart,
            cursor,
            files.Values.Sum(f => (long)f.Length),
            files.Count,
            directories.Count - 1,
            StagedFiles,
            StagedBytes,
            ScratchBytes,
            files.Count(kv =>
                kv.Value.SortOffset != long.MaxValue && positions[kv.Key] != kv.Value.SortOffset
            )
        );
        scratch.Flush();
        output.Position = 0;
        var buffer = new byte[1024 * 1024];
        var zeros = new byte[buffer.Length];
        void Pad(long end)
        {
            if (end < output.Position)
                throw new InvalidOperationException("Overlapping rebuild layout.");
            while (output.Position < end)
            {
                int n = (int)Math.Min(zeros.Length, end - output.Position);
                output.Write(zeros, 0, n);
            }
        }
        CopyRange(source, 0, prefixLength, output, buffer);
        Pad(fstOffset);
        output.Write(final.Bytes);
        Pad(fstOffset + fstCapacity);
        for (int i = 0; i < physical.Length; i++)
        {
            string p = physical[i];
            var f = files[p];
            Pad(positions[p]);
            CopyRange(Input(f), f.Position, f.Length, output, buffer);
            progress?.Invoke(i + 1, physical.Length, p);
        }
        Pad(capacity);
        // Retain DOL/apploader offsets and FST RAM-address field; update only the game
        // ID, FST tuple and user area (0x434 start, 0x438 length, matching legacy layout).
        output.Position = 0;
        output.Write(Encoding.ASCII.GetBytes(GameId));
        Span<byte> h = stackalloc byte[12];
        BinaryPrimitives.WriteUInt32BigEndian(h, checked((uint)fstOffset));
        BinaryPrimitives.WriteUInt32BigEndian(h[4..], checked((uint)final.Bytes.Length));
        BinaryPrimitives.WriteUInt32BigEndian(h[8..], checked((uint)fstCapacity));
        output.Position = 0x424;
        output.Write(h);
        BinaryPrimitives.WriteUInt32BigEndian(h, checked((uint)dataStart));
        BinaryPrimitives.WriteUInt32BigEndian(h[4..], checked((uint)(cursor - dataStart)));
        output.Position = 0x434;
        output.Write(h[..8]);
        output.Flush();
        timing?.Invoke("ISO layout / reconstruction", Stopwatch.GetElapsedTime(started));
        started = Stopwatch.GetTimestamp();
        // Always parse actual final metadata, even with optional content audit disabled.
        using var reopened = new GameCubeIso(output, true);
        Require(
            output.Length == capacity
                && reopened.GameId == GameId
                && reopened.FstOffset == fstOffset
                && reopened.FstLength == final.Bytes.Length
                && reopened.FstCapacity == fstCapacity,
            "header/FST"
        );
        Require(
            reopened
                .GetDirectories()
                .SequenceEqual(final.Entries.Where(e => e.File == null).Select(e => e.Path)),
            "directory order"
        );
        Require(
            reopened
                .GetFiles()
                .SequenceEqual(final.Entries.Where(e => e.File != null).Select(e => e.File!)),
            "file table and offsets"
        );
        Span<byte> userArea = stackalloc byte[8];
        output.Position = 0x434;
        output.ReadExactly(userArea);
        Require(
            BinaryPrimitives.ReadUInt32BigEndian(userArea) == dataStart
                && BinaryPrimitives.ReadUInt32BigEndian(userArea[4..]) == cursor - dataStart,
            "user-area header"
        );
        if (audit)
        {
            byte[] other = new byte[buffer.Length];
            // Compare boot/BI2/apploader/DOL and preserved prefix except edited header bytes.
            CompareRange(source, 6, output, 6, 0x424 - 6, buffer, other);
            CompareRange(source, 0x430, output, 0x430, 4, buffer, other);
            CompareRange(source, 0x43C, output, 0x43C, prefixLength - 0x43C, buffer, other);
            void CheckZero(long start, long end)
            {
                output.Position = start;
                while (start < end)
                {
                    int n = (int)Math.Min(buffer.Length, end - start);
                    output.ReadExactly(buffer.AsSpan(0, n));
                    Require(
                        buffer.AsSpan(0, n).IndexOfAnyExcept((byte)0) < 0,
                        "nonzero padding at 0x" + start.ToString("X")
                    );
                    start += n;
                }
            }
            CheckZero(prefixLength, fstOffset);
            CheckZero(fstOffset + final.Bytes.Length, fstOffset + fstCapacity);
            long last = fstOffset + fstCapacity;
            foreach (string p in physical)
            {
                var f = files[p];
                CheckZero(last, positions[p]);
                CompareRange(Input(f), f.Position, output, positions[p], f.Length, buffer, other);
                last = positions[p] + f.Length;
            }
            CheckZero(last, capacity);
        }
        timing?.Invoke(
            audit ? "ISO binary audit" : "ISO structural verification",
            Stopwatch.GetElapsedTime(started)
        );
        return result;
    }

    private static void Require(bool condition, string label)
    {
        if (!condition)
            throw new InvalidDataException("Rebuild audit failed: " + label);
    }

    private static void CopyRange(
        Stream input,
        long offset,
        long length,
        Stream output,
        byte[] buffer
    )
    {
        input.Position = offset;
        while (length > 0)
        {
            int n = (int)Math.Min(buffer.Length, length);
            input.ReadExactly(buffer.AsSpan(0, n));
            output.Write(buffer, 0, n);
            length -= n;
        }
    }

    private static void CompareRange(
        Stream a,
        long apos,
        Stream b,
        long bpos,
        long length,
        byte[] ab,
        byte[] bb
    )
    {
        a.Position = apos;
        b.Position = bpos;
        while (length > 0)
        {
            int n = (int)Math.Min(ab.Length, length);
            a.ReadExactly(ab.AsSpan(0, n));
            b.ReadExactly(bb.AsSpan(0, n));
            Require(
                ab.AsSpan(0, n).SequenceEqual(bb.AsSpan(0, n)),
                "content at output 0x" + (b.Position - n).ToString("X")
            );
            length -= n;
        }
    }

    public void Dispose()
    {
        if (disposed)
            return;
        if (rebuilding)
            throw new InvalidOperationException("Cannot dispose the overlay during rebuild.");
        disposed = true;
        original.Dispose();
        if (!leaveOpen)
        {
            try
            {
                scratch.Dispose();
            }
            finally
            {
                source.Dispose();
            }
        }
    }
}
