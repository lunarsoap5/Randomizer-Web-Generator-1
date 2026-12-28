using System.Buffers.Binary;
using System.Text;

namespace RarcTools.GCRebuilder;

/// <summary>Direct access to the FST of a standard, unencrypted GameCube disc image.
/// Not thread-safe. All positions are absolute byte offsets. No full-image buffering.</summary>
public sealed class GameCubeIso : IIsoFileSystem, IDisposable
{
    public const long FullDiscSize = 1459978240;
    private const int MaxFstBytes = 16 * 1024 * 1024;
    private readonly Stream stream;
    private readonly bool leaveOpen;
    private long fstOffset;
    private long fstEnd;
    private long fstCapacity;
    private readonly long systemDataEnd;
    private readonly List<string> entryOrder = new();
    private readonly HashSet<string> directories = new(StringComparer.Ordinal) { "" };

    internal sealed record TreeEntry(string Path, IsoFile? File);

    private readonly List<FreeRange> freeRanges = new();
    public const int DefaultFileAlignment = 2048;

    public sealed record FreeRange(long Offset, long Length)
    {
        public long End
        {
            get { return checked(Offset + Length); }
        }
    }

    private readonly Dictionary<string, IsoFile> files = new(StringComparer.Ordinal);
    private bool disposed;

    public sealed record IsoFile(string Path, long Offset, int Length, int EntryIndex);

    private sealed record DirectoryFrame(string Path, int Index, int End);

    public GameCubeIso(Stream stream, bool leaveOpen = false)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanRead || !stream.CanSeek)
            throw new ArgumentException("A readable, seekable stream is required.", nameof(stream));
        this.stream = stream;
        this.leaveOpen = leaveOpen;
        if (stream.Length < 0x2440 || stream.Length > FullDiscSize)
            throw new InvalidDataException("Unsupported GameCube image size.");
        Span<byte> header = stackalloc byte[0x430];
        ReadAt(0, header);
        if (U32(header, 0x1C) != 0xC2339F3D || U32(header, 0x18) == 0x5D1C9EA3)
            throw new InvalidDataException(
                "Expected a GameCube ISO (not Wii or a compressed image)."
            );
        GameId = Encoding.ASCII.GetString(header[..6]);
        fstOffset = U32(header, 0x424);
        long fstLength = U32(header, 0x428);
        if (fstOffset < 0x2440 || fstLength < 12 || fstLength > MaxFstBytes)
            throw new InvalidDataException("Invalid or unsupported FST size/location.");
        CheckRange(fstOffset, fstLength);
        fstEnd = fstOffset + fstLength;
        byte[] fst = new byte[(int)fstLength];
        ReadAt(fstOffset, fst);
        // Include the reserved FST capacity, not just its currently used bytes.
        long reservedFstLength = Math.Max(fstLength, (long)U32(header, 0x42C));
        CheckRange(fstOffset, reservedFstLength);
        fstCapacity = reservedFstLength;
        systemDataEnd = SystemDataEnd(header);
        if (fstCapacity > MaxFstBytes)
            throw new InvalidDataException("Unsupported FST capacity.");
        ParseFst(fst);
    }

    public string GameId { get; private set; }
    public bool HasPhysicalOffsets
    {
        get { return true; }
    }
    internal long ProtectedSystemEnd
    {
        get { return systemDataEnd; }
    }

    /// <summary>Change only the six ASCII ID bytes at disc offset zero.
    /// Does not convert the game region, executable or save format.</summary>
    public void SetGameId(string gameId)
    {
        EnsureOpen();
        ArgumentNullException.ThrowIfNull(gameId);
        if (gameId.Length != 6 || gameId.Any(c => !(c is >= 'A' and <= 'Z' or >= '0' and <= '9')))
            throw new ArgumentException(
                "Expected six uppercase ASCII letters or digits.",
                nameof(gameId)
            );
        if (GameId == gameId)
            return;
        if (!stream.CanWrite)
            throw new NotSupportedException("Image is read-only.");
        stream.Position = 0;
        stream.Write(Encoding.ASCII.GetBytes(gameId));
        GameId = gameId;
    }

    /// <summary>Change the last two ID characters, retaining the game and region prefix.</summary>
    public void SetMakerCode(string makerCode)
    {
        EnsureOpen();
        ArgumentNullException.ThrowIfNull(makerCode);
        if (makerCode.Length != 2)
            throw new ArgumentException("Expected two characters.", nameof(makerCode));
        SetGameId(GameId[..4] + makerCode);
    }

    public IReadOnlyList<IsoFile> GetFiles()
    {
        EnsureOpen();
        return files.Values.OrderBy(f => f.EntryIndex).ToArray();
    }

    public bool FileExists(string path)
    {
        EnsureOpen();
        return files.ContainsKey(Normalize(path));
    }

    public IsoFile GetFile(string path)
    {
        EnsureOpen();
        return files.TryGetValue(Normalize(path), out var file)
            ? file
            : throw new FileNotFoundException("File not present in ISO.", path);
    }

    // Prefer CopyFileTo for large assets; ExtractFile is for individual bounded assets.
    public byte[] ExtractFile(string path, int maxBytes = 64 * 1024 * 1024)
    {
        var file = GetFile(path);
        if (maxBytes < 0 || file.Length > maxBytes)
            throw new InvalidOperationException(
                "Asset exceeds extraction limit; use CopyFileTo instead."
            );
        byte[] data = new byte[file.Length];
        ReadAt(file.Offset, data);
        return data;
    }

    public void CopyFileTo(string path, Stream destination)
    {
        ArgumentNullException.ThrowIfNull(destination);
        if (ReferenceEquals(stream, destination) || !destination.CanWrite)
            throw new ArgumentException(
                "Use a separate writable destination.",
                nameof(destination)
            );
        var file = GetFile(path);
        stream.Position = file.Offset;
        byte[] buffer = new byte[128 * 1024];
        int remaining = file.Length;
        while (remaining > 0)
        {
            int count = Math.Min(remaining, buffer.Length);
            stream.ReadExactly(buffer.AsSpan(0, count));
            destination.Write(buffer, 0, count);
            remaining -= count;
        }
    }

    /// <summary>Declare a byte range independently verified to be unused by the game,
    /// including non-FST references. This does not inspect or overwrite its contents.
    /// Registration is session-local and does not persist on reopening the image.</summary>
    public void RegisterVerifiedFreeSpace(long offset, long length)
    {
        EnsureOpen();
        if (length <= 0)
            throw new ArgumentOutOfRangeException(nameof(length));
        CheckRange(offset, length);
        if (IntersectsProtected(offset, length))
            throw new InvalidDataException("Free space intersects reserved system data.");
        if (files.Values.Any(f => f.Length > 0 && Overlaps(offset, length, f.Offset, f.Length)))
            throw new InvalidDataException("Free space intersects an indexed file.");
        AddFreeRange(offset, length);
    }

    public IReadOnlyList<FreeRange> GetVerifiedFreeSpace()
    {
        EnsureOpen();
        return freeRanges.ToArray();
    }

    /// <summary>Replace an FST file on a disposable working image. Uses the original
    /// extent, adjacent verified free space, or an aligned verified relocation range.
    /// No guessed padding, no image expansion. Discard the image on I/O failure.</summary>
    public void ReplaceFile(string path, ReadOnlySpan<byte> data)
    {
        ReplaceFile(path, data, DefaultFileAlignment);
    }

    /// <param name="alignment">Power-of-two alignment for a relocated file, in bytes.
    /// Choose a stronger alignment for assets with special streaming requirements.</param>
    public void ReplaceFile(string path, ReadOnlySpan<byte> data, int alignment)
    {
        var file = GetFile(path);
        if (!stream.CanWrite)
            throw new NotSupportedException("Image is read-only.");
        if (alignment <= 0 || (alignment & (alignment - 1)) != 0)
            throw new ArgumentOutOfRangeException(nameof(alignment), "Expected a power of two.");
        if (file.Length == 0 && data.Length == 0)
            return;
        if (file.Length > 0)
        {
            if (IntersectsProtected(file.Offset, file.Length))
                throw new InvalidDataException("Refusing to write into reserved system data.");
            foreach (var other in files.Values)
                if (
                    other.EntryIndex != file.EntryIndex
                    && other.Length > 0
                    && Overlaps(file.Offset, file.Length, other.Offset, other.Length)
                )
                    throw new InvalidDataException(
                        "Refusing to modify overlapping/aliased file extents."
                    );
        }

        long destination = file.Offset;
        bool relocate = false;
        int growth = data.Length - file.Length;
        if (growth > 0)
        {
            long oldEnd = file.Offset + file.Length;
            if (file.Length == 0 || !IsFree(oldEnd, growth))
            {
                // Preserve at least the old file's alignment, up to 32 KiB, on relocation.
                int requiredAlignment = alignment;
                if (file.Offset > 0)
                    while (
                        requiredAlignment < 0x8000 && file.Offset % (requiredAlignment * 2L) == 0
                    )
                        requiredAlignment *= 2;
                destination = FindFreeRange(data.Length, requiredAlignment);
                relocate = true;
            }
        }
        // All capacity and overlap checks above occur before the first write.
        CheckRange(destination, data.Length);
        stream.Position = destination;
        stream.Write(data);
        if (!relocate && growth < 0)
            ClearBytes(file.Offset + data.Length, -growth);

        if (destination != file.Offset || data.Length != file.Length)
        {
            Span<byte> entry = stackalloc byte[8];
            BinaryPrimitives.WriteUInt32BigEndian(entry, checked((uint)destination));
            BinaryPrimitives.WriteUInt32BigEndian(entry[4..], (uint)data.Length);
            stream.Position = fstOffset + file.EntryIndex * 12L + 4;
            stream.Write(entry);
            files[file.Path] = file with { Offset = destination, Length = data.Length };
        }
        // Change allocator state only after the on-disk metadata update succeeds.
        if (relocate)
        {
            ConsumeFreeRange(destination, data.Length);
            // The previous file extent is now unreferenced by the FST. Do not
            // automatically reuse it: the caller may need to verify raw references.
        }
        else if (growth > 0)
            ConsumeFreeRange(file.Offset + file.Length, growth);
        else if (growth < 0)
        {
            // The cleared tail of a file we just shrank is available for this session.
            AddFreeRange(file.Offset + data.Length, -growth);
        }
    }

    /// <summary>Opt in to exact-size automatic FST growth using registered free space.
    /// Default false preserves Phase 3 behavior. Reserve extra capacity explicitly
    /// to reduce repeated relocation. Game-specific loader limits are caller policy.</summary>
    public bool AutoGrowFst { get; set; }
    public long FstOffset
    {
        get
        {
            EnsureOpen();
            return fstOffset;
        }
    }
    public long FstCapacity
    {
        get
        {
            EnsureOpen();
            return fstCapacity;
        }
    }
    public long FstLength
    {
        get
        {
            EnsureOpen();
            return fstEnd - fstOffset;
        }
    }

    public IReadOnlyList<string> GetDirectories()
    {
        EnsureOpen();
        return entryOrder.Where(directories.Contains).ToArray();
    }

    public bool DirectoryExists(string path)
    {
        EnsureOpen();
        return directories.Contains(path == "" || path == "/" ? "" : ValidateTreePath(path));
    }

    /// <summary>Create one directory. Its parent must already exist.</summary>
    public void CreateDirectory(string path)
    {
        EnsureStructuralWrite();
        path = ValidateTreePath(path);
        RequireNewPath(path);
        var entries = SnapshotTree();
        entries.Add(new(path, null));
        CommitTree(BuildTree(entries));
    }

    /// <summary>Remove an empty directory; recursive removal is intentionally unsupported.</summary>
    public void RemoveDirectory(string path)
    {
        EnsureStructuralWrite();
        path = ValidateTreePath(path);
        if (!directories.Contains(path))
            throw new DirectoryNotFoundException(path);
        if (entryOrder.Any(p => p.StartsWith(path + "/", StringComparison.Ordinal)))
            throw new InvalidOperationException("Directory is not empty.");
        var entries = SnapshotTree();
        entries.RemoveAll(e => e.Path == path);
        CommitTree(BuildTree(entries));
    }

    /// <summary>Add a file using only explicitly verified or session-reclaimed free space.
    /// Empty files require no data allocation. Parent directory must exist.</summary>
    public void AddFile(string path, ReadOnlySpan<byte> data, int alignment = DefaultFileAlignment)
    {
        EnsureStructuralWrite();
        path = ValidateTreePath(path);
        RequireNewPath(path);
        if (alignment <= 0 || (alignment & (alignment - 1)) != 0)
            throw new ArgumentOutOfRangeException(nameof(alignment), "Expected a power of two.");
        long offset = data.IsEmpty ? 0 : FindFreeRange(data.Length, alignment);
        CheckRange(offset, data.Length);
        var entries = SnapshotTree();
        entries.Add(new(path, new IsoFile(path, offset, data.Length, 0)));
        // Build and validate all metadata before touching the image or allocator.
        var plan = BuildTree(entries);
        var allocation = PlanFst(plan.Bytes.Length, offset, data.Length);
        if (!data.IsEmpty)
        {
            stream.Position = offset;
            stream.Write(data);
        }
        CommitTree(plan, allocation);
        if (!data.IsEmpty)
            ConsumeFreeRange(offset, data.Length);
    }

    /// <summary>Remove the FST reference only. Old bytes are preserved and are not
    /// automatically reusable because raw game references may exist.</summary>
    public void RemoveFile(string path)
    {
        EnsureStructuralWrite();
        var file = GetFile(ValidateTreePath(path));
        var entries = SnapshotTree();
        entries.RemoveAll(e => e.Path == file.Path);
        CommitTree(BuildTree(entries));
    }

    /// <summary>Rename or move a file without copying its contents or changing its offset.</summary>
    public void MoveFile(string sourcePath, string destinationPath)
    {
        EnsureStructuralWrite();
        var file = GetFile(ValidateTreePath(sourcePath));
        destinationPath = ValidateTreePath(destinationPath);
        if (file.Path == destinationPath)
            return;
        RequireNewPath(destinationPath);
        var entries = SnapshotTree();
        int index = entries.FindIndex(e => e.Path == file.Path);
        entries[index] = new(destinationPath, file with { Path = destinationPath });
        CommitTree(BuildTree(entries));
    }

    internal static string ParentPath(string path)
    {
        int slash = path.LastIndexOf('/');
        return slash < 0 ? "" : path[..slash];
    }

    internal static string ValidateTreePath(string path)
    {
        path = Normalize(path);
        if (path.Length == 0 || path.Length > 4096)
            throw new ArgumentException("Invalid FST path.", nameof(path));
        var parts = path.Split('/');
        if (
            parts.Length > 127
            || parts.Any(p =>
                p.Length == 0 || p.Length > 255 || p is "." or ".." || p.Any(c => c == 0 || c > 255)
            )
        )
            throw new ArgumentException(
                "Invalid FST path component (Latin-1 byte names only).",
                nameof(path)
            );
        return path;
    }

    private void RequireNewPath(string path)
    {
        if (files.ContainsKey(path) || directories.Contains(path))
            throw new IOException("An entry already exists at that path.");
        if (!directories.Contains(ParentPath(path)))
            throw new DirectoryNotFoundException(ParentPath(path));
    }

    private void EnsureStructuralWrite()
    {
        EnsureOpen();
        if (!stream.CanWrite)
            throw new NotSupportedException("Image is read-only.");
        // Conservative: structural changes are supported only with all boot data
        // preceding the FST and no indexed file in its reserved capacity.
        if (
            systemDataEnd > fstOffset
            || files.Values.Any(f =>
                f.Length > 0 && Overlaps(f.Offset, f.Length, fstOffset, fstCapacity)
            )
        )
            throw new InvalidDataException("FST capacity overlaps system or indexed file data.");
    }

    internal List<TreeEntry> SnapshotTree()
    {
        return entryOrder
            .Select(path => new TreeEntry(
                path,
                files.TryGetValue(path, out var file) ? file : null
            ))
            .ToList();
    }

    internal sealed record TreePlan(byte[] Bytes, List<TreeEntry> Entries);

    internal static TreePlan BuildTree(List<TreeEntry> entries)
    {
        var children = entries
            .GroupBy(e => ParentPath(e.Path))
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
        int count = checked(entries.Count + 1);
        long tableSize = count * 12L;
        if (tableSize > MaxFstBytes)
            throw new NotSupportedException("FST exceeds supported serialization limit.");
        byte[] table = new byte[(int)tableSize];
        using var names = new MemoryStream();
        var ordered = new List<TreeEntry>(entries.Count);
        int next = 1;
        Put32(table, 0, 0x01000000);
        Put32(table, 8, (uint)count);

        void Visit(string parent, int parentIndex, int depth)
        {
            if (!children.TryGetValue(parent, out var list))
                return;
            if (depth >= 128)
                throw new InvalidDataException("FST directory nesting too deep.");
            foreach (var entry in list)
            {
                int index = next++;
                int pos = index * 12;
                string name = entry.Path[(entry.Path.LastIndexOf('/') + 1)..];
                byte[] nameBytes = Encoding.Latin1.GetBytes(name);
                if (
                    names.Length > 0xFFFFFF
                    || tableSize + names.Length + nameBytes.Length + 1 > MaxFstBytes
                )
                    throw new NotSupportedException("FST exceeds supported serialization limit.");
                uint nameOffset = (uint)names.Length;
                names.Write(nameBytes);
                names.WriteByte(0);
                if (entry.File is IsoFile file)
                {
                    Put32(table, pos, nameOffset);
                    Put32(table, pos + 4, checked((uint)file.Offset));
                    Put32(table, pos + 8, checked((uint)file.Length));
                    ordered.Add(new(entry.Path, file with { EntryIndex = index }));
                }
                else
                {
                    Put32(table, pos, 0x01000000 | nameOffset);
                    Put32(table, pos + 4, (uint)parentIndex);
                    ordered.Add(entry);
                    Visit(entry.Path, index, depth + 1);
                    Put32(table, pos + 8, (uint)next);
                }
            }
        }
        Visit("", 0, 1);
        if (next != count)
            throw new InvalidDataException("Invalid FST tree.");
        byte[] result = new byte[checked((int)(tableSize + names.Length))];
        table.CopyTo(result, 0);
        names.ToArray().CopyTo(result, table.Length);
        return new(result, ordered);
    }

    private sealed record FstAllocation(
        long Offset,
        long Capacity,
        long ConsumeOffset,
        long ConsumeLength
    );

    /// <summary>Reserve at least capacity bytes for the FST. Requires explicitly
    /// verified space for any growth. Never extends the disc or moves game files.</summary>
    public void ReserveFstCapacity(int capacity)
    {
        EnsureStructuralWrite();
        if (capacity < FstLength || capacity > MaxFstBytes)
            throw new ArgumentOutOfRangeException(nameof(capacity));
        if (capacity <= fstCapacity)
            return;
        var allocation = PlanFst(capacity, forceGrowth: true);
        byte[] bytes = new byte[checked((int)FstLength)];
        ReadAt(fstOffset, bytes);
        WriteFst(bytes, allocation);
    }

    private FstAllocation PlanFst(
        int required,
        long excludeOffset = 0,
        int excludeLength = 0,
        bool forceGrowth = false
    )
    {
        if (required <= fstCapacity)
            return new(fstOffset, fstCapacity, 0, 0);
        if (!forceGrowth && !AutoGrowFst)
            throw new NotSupportedException(
                "FST exceeds reserved capacity; reserve capacity or enable AutoGrowFst."
            );
        if (required > MaxFstBytes)
            throw new NotSupportedException("FST exceeds supported serialization limit.");
        long end = fstOffset + fstCapacity;
        long growth = required - fstCapacity;
        if (IsFree(end, growth) && !OverlapsNonEmpty(end, growth, excludeOffset, excludeLength))
            return new(fstOffset, required, end, growth);
        // A pending AddFile allocation is excluded from FST placement. Search both
        // sides of that extent without mutating the live allocator during planning.
        foreach (var range in freeRanges)
        {
            long start = (range.Offset + DefaultFileAlignment - 1L) & ~(DefaultFileAlignment - 1L);
            if (OverlapsNonEmpty(start, required, excludeOffset, excludeLength))
                start =
                    (excludeOffset + excludeLength + DefaultFileAlignment - 1L)
                    & ~(DefaultFileAlignment - 1L);
            if (start >= range.Offset && start <= range.End && required <= range.End - start)
                return new(start, required, start, required);
        }
        throw new NotSupportedException(
            "No verified space fits the expanded FST; reconstruction required."
        );
    }

    private static bool OverlapsNonEmpty(long a, long al, long b, long bl)
    {
        return al > 0 && bl > 0 && Overlaps(a, al, b, bl);
    }

    private bool IntersectsProtected(long offset, long length)
    {
        return length > 0
            && (offset < systemDataEnd || Overlaps(offset, length, fstOffset, fstCapacity));
    }

    private void WriteFst(byte[] bytes, FstAllocation allocation)
    {
        // Planning is complete before writing. Physical I/O errors are not transactional.
        // Leave the old FST untouched on relocation and do not reclaim it implicitly.
        CheckRange(allocation.Offset, allocation.Capacity);
        stream.Position = allocation.Offset;
        stream.Write(bytes);
        // Clear newly reserved slack, but preserve existing reserved padding on normal edits.
        if (allocation.Offset != fstOffset || allocation.Capacity > fstCapacity)
        {
            long clearStart = allocation.Offset + bytes.Length;
            if (allocation.Offset == fstOffset)
                clearStart = Math.Max(clearStart, fstOffset + fstCapacity);
            int clearLength = checked((int)(allocation.Offset + allocation.Capacity - clearStart));
            if (clearLength > 0)
                ClearBytes(clearStart, clearLength);
        }
        // Update offset, used length and maximum length together.
        Span<byte> header = stackalloc byte[12];
        BinaryPrimitives.WriteUInt32BigEndian(header, checked((uint)allocation.Offset));
        BinaryPrimitives.WriteUInt32BigEndian(header[4..], (uint)bytes.Length);
        BinaryPrimitives.WriteUInt32BigEndian(header[8..], checked((uint)allocation.Capacity));
        stream.Position = 0x424;
        stream.Write(header);
        if (allocation.ConsumeLength > 0)
            ConsumeFreeRange(allocation.ConsumeOffset, allocation.ConsumeLength);
        fstOffset = allocation.Offset;
        fstCapacity = allocation.Capacity;
        fstEnd = fstOffset + bytes.Length;
    }

    private void CommitTree(TreePlan plan)
    {
        CommitTree(plan, PlanFst(plan.Bytes.Length));
    }

    private void CommitTree(TreePlan plan, FstAllocation allocation)
    {
        WriteFst(plan.Bytes, allocation);
        files.Clear();
        directories.Clear();
        directories.Add("");
        entryOrder.Clear();
        foreach (var entry in plan.Entries)
        {
            entryOrder.Add(entry.Path);
            if (entry.File is IsoFile file)
                files.Add(entry.Path, file);
            else
                directories.Add(entry.Path);
        }
    }

    private static void Put32(byte[] bytes, int offset, uint value)
    {
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(offset, 4), value);
    }

    private static bool Overlaps(long a, long al, long b, long bl)
    {
        return a < b + bl && b < a + al;
    }

    private void AddFreeRange(long offset, long length)
    {
        long end = offset + length;
        for (int i = freeRanges.Count - 1; i >= 0; i--)
        {
            var range = freeRanges[i];
            if (range.End < offset || range.Offset > end)
                continue;
            offset = Math.Min(offset, range.Offset);
            end = Math.Max(end, range.End);
            freeRanges.RemoveAt(i);
        }
        freeRanges.Add(new(offset, end - offset));
        freeRanges.Sort((a, b) => a.Offset.CompareTo(b.Offset));
    }

    private bool IsFree(long offset, long length)
    {
        return freeRanges.Any(r =>
            offset >= r.Offset && offset <= r.End && length <= r.End - offset
        );
    }

    private long FindFreeRange(int length, int alignment)
    {
        foreach (var range in freeRanges)
        {
            long start = (range.Offset + alignment - 1L) & ~(alignment - 1L);
            if (start <= range.End && length <= range.End - start)
                return start;
        }
        throw new NotSupportedException(
            "No verified free space fits the replacement. Register a verified range or rebuild the ISO."
        );
    }

    private void ConsumeFreeRange(long offset, long length)
    {
        for (int i = 0; i < freeRanges.Count; i++)
        {
            var range = freeRanges[i];
            if (offset < range.Offset || offset > range.End || length > range.End - offset)
                continue;
            freeRanges.RemoveAt(i);
            if (offset > range.Offset)
                AddFreeRange(range.Offset, offset - range.Offset);
            long end = offset + length;
            if (end < range.End)
                AddFreeRange(end, range.End - end);
            return;
        }
        throw new InvalidOperationException("Free-space allocator state is inconsistent.");
    }

    private void ClearBytes(long offset, int length)
    {
        stream.Position = offset;
        byte[] zeros = new byte[Math.Min(128 * 1024, length)];
        while (length > 0)
        {
            int count = Math.Min(length, zeros.Length);
            stream.Write(zeros, 0, count);
            length -= count;
        }
    }

    // Protect the apploader and DOL even if a nonstandard image places them
    // beyond the FST. A zero DOL pointer is allowed for synthetic fixtures.
    private long SystemDataEnd(ReadOnlySpan<byte> header)
    {
        long end = 0x2440;
        if (stream.Length >= 0x2460)
        {
            Span<byte> app = stackalloc byte[0x20];
            ReadAt(0x2440, app);
            long appLength = 0x20L + U32(app, 0x14) + U32(app, 0x18);
            CheckRange(0x2440, appLength);
            end = 0x2440 + appLength;
        }
        long dolOffset = U32(header, 0x420);
        if (dolOffset != 0)
        {
            if (dolOffset < 0x2440)
                throw new InvalidDataException("Invalid DOL offset.");
            Span<byte> dol = stackalloc byte[0x100];
            ReadAt(dolOffset, dol);
            long dolLength = 0x100;
            for (int i = 0; i < 18; i++)
            {
                long offset = U32(dol, i * 4);
                long size = U32(dol, 0x90 + i * 4);
                if (size == 0)
                    continue;
                if (offset < 0x100)
                    throw new InvalidDataException("Invalid DOL section offset.");
                dolLength = Math.Max(dolLength, offset + size);
            }
            CheckRange(dolOffset, dolLength);
            end = Math.Max(end, dolOffset + dolLength);
        }
        return end;
    }

    public void Flush()
    {
        EnsureOpen();
        stream.Flush();
    }

    private void ParseFst(byte[] fst)
    {
        uint root = U32(fst, 0);
        uint count = U32(fst, 8);
        if (root != 0x01000000 || U32(fst, 4) != 0 || count == 0 || count > fst.Length / 12)
            throw new InvalidDataException("Invalid FST root entry.");
        int namesStart = checked((int)count * 12);
        var stack = new Stack<DirectoryFrame>();
        stack.Push(new("", 0, (int)count));
        var paths = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 1; i < count; i++)
        {
            while (stack.Count > 0 && i == stack.Peek().End)
                stack.Pop();
            if (stack.Count == 0 || i > stack.Peek().End)
                throw new InvalidDataException("Invalid FST directory nesting.");
            var parent = stack.Peek();
            int entry = i * 12;
            uint typeName = U32(fst, entry);
            uint type = typeName >> 24;
            int nameOffset = checked(namesStart + (int)(typeName & 0x00FFFFFF));
            if (nameOffset >= fst.Length)
                throw new InvalidDataException("Invalid FST name pointer.");
            int terminator = Array.IndexOf(fst, (byte)0, nameOffset);
            if (terminator < 0 || terminator == nameOffset || terminator - nameOffset > 255)
                throw new InvalidDataException("Invalid FST name.");
            // Preserve byte values; the randomizer's asset paths are ASCII.
            string name = Encoding.Latin1.GetString(fst, nameOffset, terminator - nameOffset);
            if (name is "." or ".." || name.Contains('/') || name.Contains('\\'))
                throw new InvalidDataException("Invalid FST path component.");
            string path = parent.Path.Length == 0 ? name : parent.Path + "/" + name;
            if (path.Length > 4096 || !paths.Add(path))
                throw new InvalidDataException("Excessive or duplicate FST path.");
            uint offset = U32(fst, entry + 4);
            uint length = U32(fst, entry + 8);
            if (type == 1)
            {
                if (
                    offset != parent.Index
                    || length <= i
                    || length > parent.End
                    || stack.Count >= 128
                )
                    throw new InvalidDataException("Invalid FST directory entry.");
                directories.Add(path);
                stack.Push(new(path, i, (int)length));
            }
            else if (type == 0)
            {
                CheckRange(offset, length);
                if (
                    length > int.MaxValue
                    || (length > 0 && Overlaps(offset, length, fstOffset, fstEnd - fstOffset))
                )
                    throw new InvalidDataException("Invalid FST file extent.");
                files.Add(path, new(path, offset, (int)length, i));
            }
            else
                throw new InvalidDataException("Unknown FST entry type.");
            entryOrder.Add(path);
        }
    }

    private static uint U32(ReadOnlySpan<byte> data, int offset)
    {
        return BinaryPrimitives.ReadUInt32BigEndian(data.Slice(offset, 4));
    }

    private void CheckRange(long offset, long length)
    {
        if (offset < 0 || length < 0 || offset > stream.Length || length > stream.Length - offset)
            throw new InvalidDataException("Extent exceeds image bounds.");
    }

    private void ReadAt(long offset, Span<byte> destination)
    {
        CheckRange(offset, destination.Length);
        stream.Position = offset;
        stream.ReadExactly(destination);
    }

    internal static string Normalize(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return path.Replace('\\', '/').TrimStart('/');
    }

    private void EnsureOpen()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        if (!leaveOpen)
            stream.Dispose();
    }
}

/// <summary>Resource-level filesystem shared by immediate ISO writes and staged rebuilds.
/// Offset values are physical only when HasPhysicalOffsets is true; staged files may use
/// negative scratch tokens. Free-space metrics are meaningful only for direct allocation.
/// Kept here so older smoke projects linking this source still compile.</summary>
public interface IIsoFileSystem
{
    bool HasPhysicalOffsets { get; }
    string GameId { get; }
    long FstOffset { get; }
    long FstLength { get; }
    long FstCapacity { get; }
    void SetGameId(string gameId);
    void SetMakerCode(string makerCode);
    IReadOnlyList<GameCubeIso.IsoFile> GetFiles();
    IReadOnlyList<string> GetDirectories();
    GameCubeIso.IsoFile GetFile(string path);
    bool FileExists(string path);
    bool DirectoryExists(string path);
    byte[] ExtractFile(string path, int maxBytes = 64 * 1024 * 1024);
    void CopyFileTo(string path, Stream destination);
    void ReplaceFile(
        string path,
        ReadOnlySpan<byte> data,
        int alignment = GameCubeIso.DefaultFileAlignment
    );
    void AddFile(
        string path,
        ReadOnlySpan<byte> data,
        int alignment = GameCubeIso.DefaultFileAlignment
    );
    void RemoveFile(string path);
    void MoveFile(string sourcePath, string destinationPath);
    void CreateDirectory(string path);
    void RemoveDirectory(string path);
    IReadOnlyList<GameCubeIso.FreeRange> GetVerifiedFreeSpace();
    void Flush();
}
