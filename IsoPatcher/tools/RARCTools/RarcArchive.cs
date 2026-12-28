using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace RarcTools;

// Root-relative RARC view with transactional file replacement. Layout adapted from RARCDump and RARCPacker.
public enum RarcCompression
{
    Preserve,
    None,
    Yaz0,
}

public sealed class RarcArchive
{
    public const int DefaultMaxArchiveSize = 256 * 1024 * 1024;

    public sealed record Header(
        uint Size,
        uint HeaderSize,
        uint DataOffset,
        uint DataSize,
        uint MramSize,
        uint AramSize,
        uint DvdSize,
        uint NodeCount,
        uint NodeOffset,
        uint EntryCount,
        uint EntryOffset,
        uint StringSize,
        uint StringOffset,
        ushort NextFileId,
        byte SyncFileIds,
        byte ReservedByte,
        uint ReservedWord
    );

    public sealed record Node(
        int Index,
        string Type,
        string Name,
        uint NameOffset,
        ushort NameHash,
        ushort EntryCount,
        uint FirstEntry
    );

    public sealed record Entry(
        int Index,
        ushort Id,
        ushort NameHash,
        byte Flags,
        uint NameOffset,
        string Name,
        uint DataOffset,
        uint Size,
        uint Reserved
    )
    {
        public bool IsDirectory
        {
            get { return (Flags & 0x02) != 0; }
        }
    }

    public sealed record FileInfo(string Path, int NodeIndex, Entry Entry, long Offset)
    {
        public long Length
        {
            get { return Entry.Size; }
        }
    }

    private byte[] data;
    private readonly int maxArchiveSize;
    public bool IsModified { get; private set; }

    // Describes the input wrapper, not the current output preference.
    public bool IsCompressed { get; }
    private byte[]? originalCompressed;

    private sealed record Input(byte[] Raw, byte[]? Compressed);

    private Dictionary<string, FileInfo> files = new(StringComparer.Ordinal);
    private Dictionary<string, Node> directories = new(StringComparer.Ordinal);
    private List<string> filePaths = new();
    private List<string> directoryPaths = new();
    public Header Metadata { get; private set; }
    public IReadOnlyList<Node> Nodes { get; private set; }
    public IReadOnlyList<Entry> Entries { get; private set; }
    public string RootName
    {
        get { return Nodes[0].Name; }
    }

    public RarcArchive(byte[] source, int maxArchiveSize = DefaultMaxArchiveSize)
        : this(OpenArray(source, maxArchiveSize), maxArchiveSize) { }

    // Reads one archive from the current position; leaves the stream open.
    public RarcArchive(Stream source, int maxArchiveSize = DefaultMaxArchiveSize)
        : this(OpenStream(source, maxArchiveSize), maxArchiveSize) { }

    private RarcArchive(Input input, int maxArchiveSize)
        : this(input.Raw, maxArchiveSize, true)
    {
        originalCompressed = input.Compressed;
        IsCompressed = originalCompressed != null;
    }

    private RarcArchive(byte[] owned, int maxArchiveSize, bool _)
    {
        data = owned;
        this.maxArchiveSize = maxArchiveSize;
        uint U32(int p)
        {
            return BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(p, 4));
        }
        ushort U16(int p)
        {
            return BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(p, 2));
        }
        Metadata = new Header(
            U32(4),
            U32(8),
            U32(12),
            U32(16),
            U32(20),
            U32(24),
            U32(28),
            U32(32),
            U32(36),
            U32(40),
            U32(44),
            U32(48),
            U32(52),
            U16(56),
            data[58],
            data[59],
            U32(60)
        );
        var h = Metadata;
        long nodeStart = 0x20L + h.NodeOffset,
            entryStart = 0x20L + h.EntryOffset;
        long stringStart = 0x20L + h.StringOffset,
            dataStart = 0x20L + h.DataOffset;
        long nodeEnd = nodeStart + 16L * h.NodeCount,
            entryEnd = entryStart + 20L * h.EntryCount;
        long stringEnd = stringStart + h.StringSize;
        if (
            h.NodeCount == 0
            || h.NodeCount > 1_000_000
            || h.EntryCount > 1_000_000
            || nodeStart < 0x40
            || nodeEnd > entryStart
            || entryEnd > stringStart
            || stringEnd > dataStart
            || dataStart > data.Length
            || dataStart + h.DataSize > data.Length
        )
            throw Bad("Invalid or overlapping RARC tables.");
        string Name(uint offset)
        {
            if (offset >= h.StringSize)
                throw Bad("Name offset outside string table.");
            int start = (int)(stringStart + offset);
            int end = start;
            // Limit individual names to bound path allocations on untrusted input.
            while (end < stringEnd && data[end] != 0 && end - start <= 1024)
                end++;
            if (end >= stringEnd || data[end] != 0 || end == start || end - start > 1024)
                throw Bad("Invalid or unterminated RARC name.");
            return Encoding.Latin1.GetString(data, start, end - start);
        }
        var nodes = new Node[(int)h.NodeCount];
        var entries = new Entry[(int)h.EntryCount];
        for (int i = 0; i < nodes.Length; i++)
        {
            int p = (int)nodeStart + i * 16;
            uint nameOffset = U32(p + 4),
                first = U32(p + 12);
            ushort count = U16(p + 10);
            if ((long)first + count > entries.Length)
                throw Bad("Node entry range outside table.");
            nodes[i] = new Node(
                i,
                Encoding.Latin1.GetString(data, p, 4),
                Name(nameOffset),
                nameOffset,
                U16(p + 8),
                count,
                first
            );
        }
        for (int i = 0; i < entries.Length; i++)
        {
            int p = (int)entryStart + i * 20;
            uint packed = U32(p + 4),
                nameOffset = packed & 0xFFFFFF;
            var e = new Entry(
                i,
                U16(p),
                U16(p + 2),
                (byte)(packed >> 24),
                nameOffset,
                Name(nameOffset),
                U32(p + 8),
                U32(p + 12),
                U32(p + 16)
            );
            if (e.IsDirectory != (e.Id == 0xFFFF))
                throw Bad("Inconsistent directory entry flags/ID.");
            if (!e.IsDirectory && (long)e.DataOffset + e.Size > h.DataSize)
                throw Bad("File extent outside data section.");
            entries[i] = e;
        }
        Nodes = Array.AsReadOnly(nodes);
        Entries = Array.AsReadOnly(entries);
        // Preserve on-disc ordering within each node; never follow '.' or '..'.
        var visited = new bool[nodes.Length];
        var used = new bool[entries.Length];
        var stack = new Stack<(int Node, int Parent, string Path, int Depth)>();
        stack.Push((0, -1, "", 0));
        long pathChars = 0;
        while (stack.Count != 0)
        {
            var (index, parent, path, depth) = stack.Pop();
            if (visited[index] || depth > 256)
                throw Bad("Cyclic, shared or excessively deep directory tree.");
            visited[index] = true;
            directories.Add(path, nodes[index]);
            if (index != 0)
                directoryPaths.Add(path);
            var n = nodes[index];
            var children = new List<(int, int, string, int)>();
            var names = new HashSet<string>(StringComparer.Ordinal);
            for (int j = 0; j < n.EntryCount; j++)
            {
                int k = (int)n.FirstEntry + j;
                if (used[k])
                    throw Bad("Overlapping node entry ranges.");
                used[k] = true;
                var e = entries[k];
                if (!names.Add(e.Name))
                    throw Bad("Duplicate directory entry name.");
                if (e.Name == "." || e.Name == "..")
                {
                    if (!e.IsDirectory)
                        throw Bad("Invalid special directory entry.");
                    if (e.Name == "." && e.DataOffset != (uint)index)
                        throw Bad("Invalid self link.");
                    if (
                        e.Name == ".."
                        && (
                            parent < 0
                                ? e.DataOffset != uint.MaxValue && e.DataOffset != 0
                                : e.DataOffset != (uint)parent && e.DataOffset != 0
                        )
                    )
                        throw Bad("Invalid parent link.");
                    continue;
                }
                if (e.Name.IndexOfAny(new[] { '/', '\\' }) >= 0)
                    throw Bad("Invalid path component.");
                string child = path.Length == 0 ? e.Name : path + "/" + e.Name;
                pathChars += child.Length;
                if (child.Length > 4096 || pathChars > 32_000_000)
                    throw Bad("Archive path limit exceeded.");
                if (e.IsDirectory)
                {
                    if (e.DataOffset >= nodes.Length)
                        throw Bad("Directory target outside node table.");
                    children.Add(((int)e.DataOffset, index, child, depth + 1));
                }
                else
                {
                    files.Add(child, new FileInfo(child, index, e, dataStart + e.DataOffset));
                    filePaths.Add(child);
                }
            }
            for (int j = children.Count - 1; j >= 0; j--)
                stack.Push(children[j]);
        }
        if (Array.IndexOf(visited, false) >= 0 || Array.IndexOf(used, false) >= 0)
            throw Bad("Unreachable RARC nodes or entries.");
    }

    private static InvalidDataException Bad(string message)
    {
        return new(message);
    }

    private static int ValidateHeader(ReadOnlySpan<byte> header, int max)
    {
        if (max < 64)
            throw new ArgumentOutOfRangeException(nameof(max));
        if (header.Length < 64 || !header[..4].SequenceEqual("RARC"u8))
            throw Bad("Expected uncompressed RARC header.");
        uint size = BinaryPrimitives.ReadUInt32BigEndian(header[4..]);
        if (size < 64 || size > max || BinaryPrimitives.ReadUInt32BigEndian(header[8..]) != 0x20)
            throw Bad("Invalid RARC size or header size.");
        return (int)size;
    }

    private static void CheckLimit(int max)
    {
        if (max < 64)
            throw new ArgumentOutOfRangeException(nameof(max));
    }

    private static byte[] RawMember(byte[] source, int max, bool owned)
    {
        int size = ValidateHeader(source, max);
        if (size > source.Length)
            throw Bad("Truncated RARC archive.");
        return owned && size == source.Length ? source : source.AsSpan(0, size).ToArray();
    }

    private static Input OpenArray(byte[] source, int max)
    {
        ArgumentNullException.ThrowIfNull(source);
        CheckLimit(max);
        if (!Yaz0dec.IsYaz0(source))
            return new Input(RawMember(source, max, false), null);
        // A valid Yaz0 member cannot exceed literal-only encoding size. Allow
        // trailing padding within this configured bound to preserve exact input.
        if (source.LongLength > 16L + max + ((long)max + 7) / 8)
            throw Bad("Compressed input exceeds configured size limit.");
        byte[] snapshot = (byte[])source.Clone();
        return new Input(RawMember(Yaz0dec.Decode(snapshot, max), max, true), snapshot);
    }

    private static Input OpenStream(Stream source, int max)
    {
        ArgumentNullException.ThrowIfNull(source);
        CheckLimit(max);
        Span<byte> magic = stackalloc byte[4];
        try
        {
            source.ReadExactly(magic);
            if (Yaz0dec.IsYaz0(magic))
            {
                byte[] header = new byte[16];
                magic.CopyTo(header);
                source.ReadExactly(header.AsSpan(4));
                uint size = BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(4));
                if (size < 64 || size > max || size > Array.MaxLength)
                    throw Bad("Invalid or excessive Yaz0 RARC output size.");
                byte[] decoded = new byte[(int)size];
                // Replay the header and record exactly the bytes the decoder consumes.
                // Unlike copying to EOF, this supports nonseekable and concatenated streams.
                using var capture = new CaptureStream(source, header);
                using var output = new MemoryStream(decoded, writable: true);
                Yaz0dec.Decode(capture, output, max);
                return new Input(RawMember(decoded, max, true), capture.Snapshot());
            }
            Span<byte> rawHeader = stackalloc byte[64];
            magic.CopyTo(rawHeader);
            source.ReadExactly(rawHeader[4..]);
            int rawSize = ValidateHeader(rawHeader, max);
            if (source.CanSeek && source.Length - source.Position < rawSize - 64L)
                throw Bad("Truncated RARC archive.");
            byte[] result = new byte[rawSize];
            rawHeader.CopyTo(result);
            source.ReadExactly(result.AsSpan(64));
            return new Input(result, null);
        }
        catch (EndOfStreamException ex)
        {
            throw new InvalidDataException("Truncated RARC or Yaz0 header/member.", ex);
        }
    }

    // Read-only adapter; does not dispose the caller's stream or read ahead.
    private sealed class CaptureStream : Stream
    {
        private readonly Stream source;
        private readonly byte[] prefix;
        private readonly MemoryStream captured = new();
        private int prefixPosition;

        public CaptureStream(Stream source, byte[] prefix)
        {
            this.source = source;
            this.prefix = prefix;
        }

        public byte[] Snapshot()
        {
            return captured.ToArray();
        }

        public override bool CanRead
        {
            get { return true; }
        }
        public override bool CanSeek
        {
            get { return false; }
        }
        public override bool CanWrite
        {
            get { return false; }
        }
        public override long Length
        {
            get { throw new NotSupportedException(); }
        }
        public override long Position
        {
            get { throw new NotSupportedException(); }
            set { throw new NotSupportedException(); }
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            return Read(buffer.AsSpan(offset, count));
        }

        public override int Read(Span<byte> buffer)
        {
            int n;
            if (prefixPosition < prefix.Length)
            {
                n = Math.Min(buffer.Length, prefix.Length - prefixPosition);
                prefix.AsSpan(prefixPosition, n).CopyTo(buffer);
                prefixPosition += n;
            }
            else
                n = source.Read(buffer);
            captured.Write(buffer[..n]);
            return n;
        }

        public override int ReadByte()
        {
            int value =
                prefixPosition < prefix.Length ? prefix[prefixPosition++] : source.ReadByte();
            if (value >= 0)
                captured.WriteByte((byte)value);
            return value;
        }

        public override void Flush() { }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                captured.Dispose();
            base.Dispose(disposing);
        }
    }

    private static string Normalize(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return path.Replace('\\', '/').Trim('/');
    }

    public IReadOnlyList<string> GetFiles()
    {
        return filePaths.AsReadOnly();
    }

    public IReadOnlyList<string> GetDirectories()
    {
        return directoryPaths.AsReadOnly();
    }

    public bool FileExists(string path)
    {
        return files.ContainsKey(Normalize(path));
    }

    public bool DirectoryExists(string path)
    {
        return directories.ContainsKey(Normalize(path));
    }

    public FileInfo GetFile(string path)
    {
        return files.TryGetValue(Normalize(path), out var file)
            ? file
            : throw new FileNotFoundException("Archive file not found.", path);
    }

    public Node GetDirectory(string path)
    {
        return directories.TryGetValue(Normalize(path), out var node)
            ? node
            : throw new DirectoryNotFoundException(path);
    }

    public byte[] ExtractFile(string path)
    {
        var f = GetFile(path);
        return data.AsSpan((int)f.Offset, (int)f.Length).ToArray();
    }

    public void CopyFileTo(string path, Stream output)
    {
        ArgumentNullException.ThrowIfNull(output);
        var f = GetFile(path);
        int pos = (int)f.Offset,
            left = (int)f.Length;
        while (left > 0)
        {
            int count = Math.Min(left, 128 * 1024);
            output.Write(data, pos, count);
            pos += count;
            left -= count;
        }
    }

    // Replacements are committed only after the candidate archive parses successfully.
    // Metadata and file offsets always describe the current serialized snapshot.
    public void ReplaceFile(string path, byte[] replacement)
    {
        ArgumentNullException.ThrowIfNull(replacement);
        var target = GetFile(path);
        if (data.AsSpan((int)target.Offset, (int)target.Length).SequenceEqual(replacement))
            return;
        if (replacement.Length > maxArchiveSize)
            throw Bad("Replacement exceeds archive size limit.");
        int dataStart = checked((int)(0x20L + Metadata.DataOffset));
        int entryStart = checked((int)(0x20L + Metadata.EntryOffset));
        void W32(byte[] b, int p, uint v)
        {
            BinaryPrimitives.WriteUInt32BigEndian(b.AsSpan(p, 4), v);
        }
        // An alias would make an in-place change affect another file. Refuse such layouts.
        var ordered = new List<Entry>();
        foreach (var e in Entries)
            if (!e.IsDirectory)
                ordered.Add(e);
        ordered.Sort(
            (a, b) =>
            {
                int c = a.DataOffset.CompareTo(b.DataOffset);
                return c != 0 ? c : a.Index.CompareTo(b.Index);
            }
        );
        long previousEnd = 0;
        foreach (var e in ordered)
        {
            if (e.Size == 0)
                continue;
            if (e.DataOffset < previousEnd)
                throw new NotSupportedException(
                    "Overlapping RARC file extents are not supported for replacement."
                );
            previousEnd = (long)e.DataOffset + e.Size;
        }
        byte[] next;
        if (replacement.Length == target.Length)
        {
            next = (byte[])data.Clone();
            replacement.AsSpan().CopyTo(next.AsSpan((int)target.Offset));
        }
        else
        {
            var h = Metadata;
            long[] boundaries =
            {
                0,
                h.MramSize,
                (long)h.MramSize + h.AramSize,
                (long)h.MramSize + h.AramSize + h.DvdSize,
            };
            if (
                boundaries[3] != h.DataSize
                || dataStart % 32 != 0
                || dataStart + (long)h.DataSize != data.Length
            )
                throw new NotSupportedException(
                    "Unsupported RARC data section layout for resizing."
                );
            foreach (long boundary in boundaries)
                if (boundary % 32 != 0)
                    throw new NotSupportedException("Unaligned RARC load section.");
            var groups = new List<Entry>[] { new(), new(), new() };
            foreach (var e in ordered)
            {
                int group;
                switch ((e.Flags & 0x70))
                {
                    case 0x10:
                        group = 0;
                        break;
                    case 0x20:
                        group = 1;
                        break;
                    case 0x40:
                        group = 2;
                        break;
                    default:
                        group = -1;
                        break;
                }
                if (
                    group < 0
                    || e.DataOffset < boundaries[group]
                    || (long)e.DataOffset + e.Size > boundaries[group + 1]
                )
                    throw new NotSupportedException(
                        "Unsupported or inconsistent RARC load flags/section."
                    );
                groups[group].Add(e);
            }
            var offsets = new uint[Entries.Count];
            var sizes = new uint[Entries.Count];
            var sectionSizes = new uint[3];
            long cursor = 0;
            for (int g = 0; g < 3; g++)
            {
                long start = cursor;
                foreach (var e in groups[g])
                {
                    long size = e.Index == target.Entry.Index ? replacement.Length : e.Size;
                    offsets[e.Index] = checked((uint)cursor);
                    sizes[e.Index] = checked((uint)size);
                    cursor = checked((cursor + size + 31) & ~31L);
                    if (dataStart + cursor > maxArchiveSize)
                        throw Bad("Serialized archive exceeds size limit.");
                }
                sectionSizes[g] = checked((uint)(cursor - start));
            }
            next = new byte[checked((int)(dataStart + cursor))];
            data.AsSpan(0, dataStart).CopyTo(next);
            foreach (var e in ordered)
            {
                int p = entryStart + e.Index * 20;
                W32(next, p + 8, offsets[e.Index]);
                W32(next, p + 12, sizes[e.Index]);
                ReadOnlySpan<byte> bytes =
                    e.Index == target.Entry.Index
                        ? replacement.AsSpan()
                        : data.AsSpan(dataStart + (int)e.DataOffset, (int)e.Size);
                bytes.CopyTo(next.AsSpan(dataStart + (int)offsets[e.Index]));
            }
            W32(next, 4, (uint)next.Length);
            W32(next, 16, (uint)cursor);
            for (int g = 0; g < 3; g++)
                W32(next, 20 + 4 * g, sectionSizes[g]);
        }
        Commit(next);
    }

    private void Commit(byte[] next)
    {
        var candidate = new RarcArchive(next, maxArchiveSize, true);
        data = candidate.data;
        Metadata = candidate.Metadata;
        Nodes = candidate.Nodes;
        Entries = candidate.Entries;
        files = candidate.files;
        directories = candidate.directories;
        filePaths = candidate.filePaths;
        directoryPaths = candidate.directoryPaths;
        IsModified = true;
        originalCompressed = null; // No longer needed; input format remains unchanged.
    }

    // Structural edits retain the original table order where possible. The temporary
    // model is local to an edit; a failed validation never changes this instance.
    private sealed class EditNode
    {
        public string Type = "",
            Name = "";
        public ushort Hash;
        public EditNode? Parent;
        public List<EditEntry> Children = new();
    }

    private sealed class EditEntry
    {
        public string Name = "";
        public ushort Id,
            Hash;
        public byte Flags;
        public uint Size,
            Reserved,
            Offset;
        public EditNode? Target;
        public byte[]? Payload;
        public bool IsDirectory
        {
            get { return (Flags & 2) != 0; }
        }
    }

    private sealed class EditTree
    {
        public List<EditNode> Nodes = new();
        public Dictionary<string, EditNode> Paths = new(StringComparer.Ordinal);
        public ushort NextId;
    }

    private static ushort NameHash(string name)
    {
        ushort hash = 0;
        foreach (char c in name)
            hash = unchecked((ushort)(hash * 3 + (byte)c));
        return hash;
    }

    private static string EditPath(string path)
    {
        path = Normalize(path);
        if (path.Length == 0 || path.Length > 4096)
            throw new ArgumentException("Invalid archive path.");
        foreach (string part in path.Split('/'))
        {
            if (part.Length == 0 || part.Length > 1024 || part == "." || part == "..")
                throw new ArgumentException("Invalid archive path component.");
            foreach (char c in part)
                if (c == 0 || c > 255)
                    throw new ArgumentException("Names must be non-null Latin-1 characters.");
        }
        return path;
    }

    private static (EditNode Parent, string Name) Locate(EditTree tree, string path)
    {
        int slash = path.LastIndexOf('/');
        string parent = slash < 0 ? "" : path[..slash];
        if (!tree.Paths.TryGetValue(parent, out var node))
            throw new DirectoryNotFoundException(parent);
        return (node, path[(slash + 1)..]);
    }

    private static EditEntry? Find(EditNode parent, string name)
    {
        return parent.Children.Find(e => e.Name == name);
    }

    private static void CheckVacant(EditNode parent, string name)
    {
        if (Find(parent, name) != null)
            throw new IOException("Archive path already exists: " + name);
    }

    private static void Insert(EditNode parent, EditEntry entry)
    {
        int i = parent.Children.FindIndex(e => e.Name == "." || e.Name == "..");
        if (i < 0)
            parent.Children.Add(entry);
        else
            parent.Children.Insert(i, entry);
    }

    private static int LoadGroup(byte flags)
    {
        switch ((flags & 0x70))
        {
            case 0x10:
                return 0;
            case 0x20:
                return 1;
            case 0x40:
                return 2;
            default:
                return -1;
        }
    }

    private EditTree CreateEditTree()
    {
        var h = Metadata;
        long dataStart = 0x20L + h.DataOffset;
        long[] limits =
        {
            0,
            h.MramSize,
            (long)h.MramSize + h.AramSize,
            (long)h.MramSize + h.AramSize + h.DvdSize,
        };
        if (
            h.SyncFileIds > 1
            || limits[3] != h.DataSize
            || dataStart + h.DataSize != data.Length
            || dataStart % 32 != 0
        )
            throw new NotSupportedException("Unsupported structural edit layout.");
        foreach (long limit in limits)
            if (limit % 32 != 0)
                throw new NotSupportedException("Unaligned load section.");
        var ordered = new List<Entry>();
        var ids = new HashSet<ushort>();
        foreach (var e in Entries)
        {
            if (e.IsDirectory)
                continue;
            int g = LoadGroup(e.Flags);
            if (g < 0 || e.DataOffset < limits[g] || (long)e.DataOffset + e.Size > limits[g + 1])
                throw new NotSupportedException("Unsupported file load section.");
            if (h.SyncFileIds == 0 && !ids.Add(e.Id))
                throw new NotSupportedException("Duplicate independent file IDs.");
            ordered.Add(e);
        }
        ordered.Sort((a, b) => a.DataOffset.CompareTo(b.DataOffset));
        long end = 0;
        foreach (var e in ordered)
        {
            if (e.Size == 0)
                continue;
            if (e.DataOffset < end)
                throw new NotSupportedException("Overlapping file extents.");
            end = (long)e.DataOffset + e.Size;
        }
        var tree = new EditTree { NextId = h.NextFileId };
        foreach (var n in Nodes)
            tree.Nodes.Add(
                new EditNode
                {
                    Type = n.Type,
                    Name = n.Name,
                    Hash = n.NameHash,
                }
            );
        foreach (var pair in directories)
            tree.Paths.Add(pair.Key, tree.Nodes[pair.Value.Index]);
        foreach (var n in Nodes)
        {
            var parent = tree.Nodes[n.Index];
            for (int i = 0; i < n.EntryCount; i++)
            {
                var e = Entries[(int)n.FirstEntry + i];
                var item = new EditEntry
                {
                    Name = e.Name,
                    Id = e.Id,
                    Hash = e.NameHash,
                    Flags = e.Flags,
                    Size = e.Size,
                    Reserved = e.Reserved,
                    Offset = e.DataOffset,
                };
                if (e.IsDirectory && e.Name != "." && e.Name != "..")
                {
                    item.Target = tree.Nodes[(int)e.DataOffset];
                    item.Target.Parent = parent;
                }
                parent.Children.Add(item);
            }
        }
        return tree;
    }

    private static EditEntry Special(string name)
    {
        return new()
        {
            Name = name,
            Hash = NameHash(name),
            Id = 0xFFFF,
            Flags = 2,
            Size = 16,
        };
    }

    private static ushort AllocateId(EditTree tree)
    {
        var used = new HashSet<ushort>();
        foreach (var n in tree.Nodes)
        foreach (var e in n.Children)
            if (!e.IsDirectory)
                used.Add(e.Id);
        int id = tree.NextId;
        while (id < 0xFFFF && used.Contains((ushort)id))
            id++;
        if (id == 0xFFFF)
            throw new NotSupportedException("Independent file ID space exhausted.");
        tree.NextId = (ushort)(id + 1);
        return (ushort)id;
    }

    public void AddFile(string path, byte[] payload, byte flags = 0x11)
    {
        ArgumentNullException.ThrowIfNull(payload);
        path = EditPath(path);
        if ((flags & 3) != 1 || LoadGroup(flags) < 0)
            throw new ArgumentException("Invalid file attributes.", nameof(flags));
        if (payload.Length > maxArchiveSize)
            throw Bad("File exceeds archive size limit.");
        var tree = CreateEditTree();
        var (parent, name) = Locate(tree, path);
        CheckVacant(parent, name);
        ushort id = Metadata.SyncFileIds == 0 ? AllocateId(tree) : (ushort)0;
        Insert(
            parent,
            new EditEntry
            {
                Name = name,
                Hash = NameHash(name),
                Id = id,
                Flags = flags,
                Size = (uint)payload.Length,
                Payload = payload,
            }
        );
        Rebuild(tree);
    }

    public void RemoveFile(string path)
    {
        path = EditPath(path);
        var tree = CreateEditTree();
        var (parent, name) = Locate(tree, path);
        var entry = Find(parent, name);
        if (entry == null || entry.IsDirectory)
            throw new FileNotFoundException("Archive file not found.", path);
        parent.Children.Remove(entry);
        Rebuild(tree);
    }

    public void MoveFile(string sourcePath, string destinationPath)
    {
        sourcePath = EditPath(sourcePath);
        destinationPath = EditPath(destinationPath);
        _ = GetFile(sourcePath);
        if (sourcePath == destinationPath)
            return;
        var tree = CreateEditTree();
        var (source, oldName) = Locate(tree, sourcePath);
        var (destination, name) = Locate(tree, destinationPath);
        CheckVacant(destination, name);
        var item = Find(source, oldName)!;
        if (source != destination)
        {
            source.Children.Remove(item);
            Insert(destination, item);
        }
        if (item.Name != name)
        {
            item.Name = name;
            item.Hash = NameHash(name);
        }
        Rebuild(tree);
    }

    public void CreateDirectory(string path)
    {
        path = EditPath(path);
        var tree = CreateEditTree();
        var (parent, name) = Locate(tree, path);
        CheckVacant(parent, name);
        string type = name.ToUpperInvariant();
        // Keep four Latin-1 bytes; unsupported uppercase mappings retain the original character.
        char[] tag = { ' ', ' ', ' ', ' ' };
        for (int i = 0; i < Math.Min(4, name.Length); i++)
            tag[i] = i < type.Length && type[i] <= 255 ? type[i] : name[i];
        var node = new EditNode
        {
            Name = name,
            Hash = NameHash(name),
            Type = new string(tag),
            Parent = parent,
        };
        node.Children.Add(Special("."));
        node.Children.Add(Special(".."));
        tree.Nodes.Add(node);
        Insert(
            parent,
            new EditEntry
            {
                Name = name,
                Hash = NameHash(name),
                Id = 0xFFFF,
                Flags = 2,
                Size = 16,
                Target = node,
            }
        );
        Rebuild(tree);
    }

    public void RemoveDirectory(string path)
    {
        path = EditPath(path); // root removal is forbidden
        var tree = CreateEditTree();
        var (parent, name) = Locate(tree, path);
        var entry = Find(parent, name);
        if (entry?.Target is not EditNode node)
            throw new DirectoryNotFoundException(path);
        if (node.Children.Exists(e => e.Name != "." && e.Name != ".."))
            throw new IOException("Directory is not empty.");
        parent.Children.Remove(entry);
        tree.Nodes.Remove(node);
        Rebuild(tree);
    }

    private void Rebuild(EditTree tree)
    {
        static long Align(long value)
        {
            return checked((value + 31) & ~31L);
        }
        static void W32(byte[] b, int p, uint v)
        {
            BinaryPrimitives.WriteUInt32BigEndian(b.AsSpan(p, 4), v);
        }
        static void W16(byte[] b, int p, ushort v)
        {
            BinaryPrimitives.WriteUInt16BigEndian(b.AsSpan(p, 2), v);
        }
        var nodeIndices = new Dictionary<EditNode, int>();
        var all = new List<(EditNode Owner, EditEntry Entry)>();
        var first = new List<int>();
        var nameOffsets = new Dictionary<string, uint>(StringComparer.Ordinal);
        using var strings = new MemoryStream();
        uint StringOffset(string name)
        {
            if (nameOffsets.TryGetValue(name, out uint offset))
                return offset;
            if (
                strings.Length + name.Length + 1 > 0x1000000
                || strings.Length + name.Length + 1 > maxArchiveSize
            )
                throw Bad("RARC string table exceeds limit.");
            offset = (uint)strings.Length;
            strings.Write(Encoding.Latin1.GetBytes(name));
            strings.WriteByte(0);
            nameOffsets.Add(name, offset);
            return offset;
        }
        StringOffset(".");
        StringOffset("..");
        for (int i = 0; i < tree.Nodes.Count; i++)
        {
            var n = tree.Nodes[i];
            nodeIndices.Add(n, i);
            StringOffset(n.Name);
            if (n.Children.Count > ushort.MaxValue)
                throw Bad("Too many entries in directory.");
            first.Add(all.Count);
            foreach (var e in n.Children)
            {
                StringOffset(e.Name);
                all.Add((n, e));
            }
        }
        if (tree.Nodes.Count > 1_000_000 || all.Count > 1_000_000)
            throw Bad("Too many RARC table entries.");
        if (Metadata.SyncFileIds == 1 && all.Count > 0xFFFF)
            throw Bad("Synchronized file ID space exhausted.");
        long ns = 0x40,
            es = Align(ns + 16L * tree.Nodes.Count),
            ss = Align(es + 20L * all.Count),
            ds = Align(ss + strings.Length);
        if (ds > maxArchiveSize)
            throw Bad("Metadata exceeds archive size limit.");
        var offsets = new Dictionary<EditEntry, uint>();
        uint[] sections = new uint[3];
        long cursor = 0;
        for (int group = 0; group < 3; group++)
        {
            long start = cursor;
            // Keep existing physical order within each load section, then append new members.
            var members = new List<EditEntry>();
            foreach (var pair in all)
                if (!pair.Entry.IsDirectory && LoadGroup(pair.Entry.Flags) == group)
                    members.Add(pair.Entry);
            // Stable ordering for equal offsets (including empty files).
            var order = new Dictionary<EditEntry, int>();
            for (int i = 0; i < members.Count; i++)
                order.Add(members[i], i);
            members.Sort(
                (a, b) =>
                {
                    int c = (a.Payload != null).CompareTo(b.Payload != null);
                    if (c != 0)
                        return c;
                    c = a.Offset.CompareTo(b.Offset);
                    return c != 0 ? c : order[a].CompareTo(order[b]);
                }
            );
            foreach (var e in members)
            {
                offsets.Add(e, checked((uint)cursor));
                cursor = Align(cursor + e.Size);
                if (ds + cursor > maxArchiveSize)
                    throw Bad("Serialized archive exceeds size limit.");
            }
            sections[group] = (uint)(cursor - start);
        }
        byte[] next = new byte[checked((int)(ds + cursor))];
        data.AsSpan(0, 64).CopyTo(next);
        W32(next, 4, (uint)next.Length);
        W32(next, 12, (uint)(ds - 0x20));
        W32(next, 16, (uint)cursor);
        for (int g = 0; g < 3; g++)
            W32(next, 20 + 4 * g, sections[g]);
        W32(next, 32, (uint)tree.Nodes.Count);
        W32(next, 36, (uint)(ns - 0x20));
        W32(next, 40, (uint)all.Count);
        W32(next, 44, (uint)(es - 0x20));
        W32(next, 48, (uint)(ds - ss));
        W32(next, 52, (uint)(ss - 0x20));
        W16(next, 56, Metadata.SyncFileIds == 1 ? (ushort)all.Count : tree.NextId);
        strings.ToArray().CopyTo(next, (int)ss);
        for (int i = 0; i < tree.Nodes.Count; i++)
        {
            var n = tree.Nodes[i];
            int p = (int)ns + 16 * i;
            Encoding.Latin1.GetBytes(n.Type).CopyTo(next, p);
            W32(next, p + 4, nameOffsets[n.Name]);
            W16(next, p + 8, n.Hash);
            W16(next, p + 10, (ushort)n.Children.Count);
            W32(next, p + 12, (uint)first[i]);
        }
        for (int i = 0; i < all.Count; i++)
        {
            var (owner, e) = all[i];
            int p = (int)es + 20 * i;
            W16(
                next,
                p,
                e.IsDirectory ? (ushort)0xFFFF
                    : Metadata.SyncFileIds == 1 ? (ushort)i
                    : e.Id
            );
            W16(next, p + 2, e.Hash);
            W32(next, p + 4, ((uint)e.Flags << 24) | nameOffsets[e.Name]);
            uint offset;
            if (e.IsDirectory)
            {
                offset =
                    e.Name == "." ? (uint)nodeIndices[owner]
                    : e.Name == ".."
                        ? (owner.Parent == null ? e.Offset : (uint)nodeIndices[owner.Parent])
                    : (uint)nodeIndices[e.Target!];
            }
            else
            {
                offset = offsets[e];
                ReadOnlySpan<byte> bytes =
                    e.Payload != null
                        ? e.Payload.AsSpan()
                        : data.AsSpan(
                            checked((int)(0x20L + Metadata.DataOffset + e.Offset)),
                            (int)e.Size
                        );
                bytes.CopyTo(next.AsSpan(checked((int)(ds + offset))));
            }
            W32(next, p + 8, offset);
            W32(next, p + 12, e.Size);
            W32(next, p + 16, e.Reserved);
        }
        Commit(next);
    }

    private bool WantsYaz0(RarcCompression compression)
    {
        switch (compression)
        {
            case RarcCompression.Preserve:
                return IsCompressed;
            case RarcCompression.None:
                return false;
            case RarcCompression.Yaz0:
                return true;
            default:
                throw new ArgumentOutOfRangeException(nameof(compression));
        }
    }

    public byte[] ToArray()
    {
        return ToArray(RarcCompression.Preserve);
    }

    public byte[] ToArray(RarcCompression compression)
    {
        if (!WantsYaz0(compression))
            return (byte[])data.Clone();
        if (originalCompressed != null)
            return (byte[])originalCompressed.Clone();
        return new Yaz0Encoder().Encode(data);
    }

    // Writes at the current position without closing, flushing or truncating the caller's stream.
    public void Save(Stream output)
    {
        Save(output, RarcCompression.Preserve);
    }

    public void Save(Stream output, RarcCompression compression)
    {
        ArgumentNullException.ThrowIfNull(output);
        if (!output.CanWrite)
            throw new ArgumentException("Stream must be writable.", nameof(output));
        bool yaz0 = WantsYaz0(compression);
        if (yaz0 && originalCompressed == null)
        {
            new Yaz0Encoder().Encode(data, output);
            return;
        }
        byte[] bytes = yaz0 ? originalCompressed! : data;
        for (int p = 0; p < bytes.Length; )
        {
            int n = Math.Min(128 * 1024, bytes.Length - p);
            output.Write(bytes, p, n);
            p += n;
        }
    }
}
