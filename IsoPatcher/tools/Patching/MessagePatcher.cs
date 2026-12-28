using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace RarcTools.Patching;

/// <summary>Uses the existing BmgTools JSON/text codec. Existing message identity and
/// section order are fixed; text and event-flow edits preserve unrelated bytes.</summary>
public sealed partial class MessagePatcher
{
    public const int DefaultMaxBytes = 32 * 1024 * 1024;
    private readonly IsoPatcher patcher;
    private readonly int maxBytes;
    private static readonly JsonSerializerOptions Options = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public MessagePatcher(IsoPatcher patcher, int maxBytes = DefaultMaxBytes)
    {
        this.patcher = patcher ?? throw new ArgumentNullException(nameof(patcher));
        this.maxBytes =
            maxBytes > 0 ? maxBytes : throw new ArgumentOutOfRangeException(nameof(maxBytes));
    }

    public List<BMGDataBlock> Read(string archivePath, string memberPath)
    {
        return ReadDocument(patcher.ReadArchiveMember(archivePath, memberPath), maxBytes);
    }

    public List<BMGDataBlock> ReadFile(string path)
    {
        return ReadDocument(patcher.ReadFile(path), maxBytes);
    }

    public IsoPatcher.PatchResult Modify(
        string archivePath,
        string memberPath,
        Action<List<BMGDataBlock>> edit
    )
    {
        byte[] EditDocument(byte[] bytes)
        {
            return EditBytes(bytes, edit, maxBytes);
        }
        return patcher.ModifyArchiveMember(archivePath, memberPath, EditDocument);
    }

    public IsoPatcher.PatchResult ModifyFile(string path, Action<List<BMGDataBlock>> edit)
    {
        byte[] EditDocument(byte[] bytes)
        {
            return EditBytes(bytes, edit, maxBytes);
        }
        return patcher.ModifyFile(path, EditDocument);
    }

    public IsoPatcher.PatchResult ReplaceMessage(
        string archivePath,
        string memberPath,
        string index,
        IEnumerable<string> lines
    )
    {
        void EditMessage(List<BMGDataBlock> document)
        {
            Find(document, null, index).text = lines.ToList();
        }
        return Modify(archivePath, memberPath, EditMessage);
    }

    public IsoPatcher.PatchResult ApplyPatch(BMGPatch patch)
    {
        ArgumentNullException.ThrowIfNull(patch);
        string path = patch.FilePath ?? throw new InvalidDataException("Missing BMG patch path.");
        int slash = path.LastIndexOf('/');
        if (slash <= 0 || !path.EndsWith(".bmg", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Expected archive/member.bmg path.");
        void EditDocument(List<BMGDataBlock> document)
        {
            ApplyChanges(
                document,
                patch.Changes ?? throw new InvalidDataException("Missing changes.")
            );
        }
        return Modify(path[..slash] + ".arc", path[(slash + 1)..], EditDocument);
    }

    private static BMGDataBlock Find(List<BMGDataBlock> d, string? section, string? index)
    {
        var matches = new List<BMGDataBlock>();
        foreach (var entry in d)
        {
            bool matchesTarget;
            if (section != null)
                matchesTarget = entry.Section == section;
            else
                matchesTarget =
                    index != null
                    && entry.index != null
                    && ParseIndex(entry.index) == ParseIndex(index);
            if (matchesTarget)
                matches.Add(entry);
        }
        if (matches.Count != 1)
            throw new InvalidDataException($"Missing or ambiguous BMG target {section}/{index}.");
        return matches[0];
    }

    private static int ParseIndex(string s)
    {
        return Convert.ToInt32(
            s.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? s[2..] : s,
            16
        );
    }

    public static void ApplyChanges(List<BMGDataBlock> d, IEnumerable<BMGChange> changes)
    {
        foreach (var c in changes)
        {
            if (c.Section == null && (c.MessageId != null || c.Operation is "add" or "remove"))
            {
                ApplyMessageChange(d, c);
                continue;
            }
            if (c.MessageId != null)
                throw new InvalidDataException("MessageId cannot identify a flow section.");
            var target = Find(d, c.Section, c.Index);
            var value = c.ChangeData.Deserialize<BMGDataBlock>()
                ?? throw new InvalidDataException("Missing change data.");
            if (c.Operation == "modify" && c.Section == null)
            {
                foreach (var prop in c.ChangeData.EnumerateObject())
                    if (prop.Name is not ("text" or "attributes"))
                        throw new NotSupportedException(
                            "Only text and attributes may be modified by message index."
                        );
                if (value.text != null)
                    target.text = value.text;
                if (value.attributes != null)
                    target.attributes = value.attributes;
            }
            else if (c.Section == "FLW1" && c.Operation == "add")
            {
                var flow = target.Data ?? throw new InvalidDataException("Missing flow data.");
                if (value.Data?.flwTable != null)
                    flow.flwTable!.AddRange(value.Data.flwTable);
                if (value.Data?.flwIndexTable != null)
                    flow.flwIndexTable!.AddRange(value.Data.flwIndexTable);
            }
            else if (c.Section == "FLW1" && c.Operation == "modify" && c.Index != null)
            {
                int i = ParseIndex(c.Index);
                var flow = target.Data!;
                if (value.Data?.flwTable != null)
                    flow.flwTable![i] = value.Data.flwTable.Single();
                if (value.Data?.flwIndexTable != null)
                    flow.flwIndexTable![i] = value.Data.flwIndexTable.Single();
            }
            else if (c.Section == "FLI1" && c.Operation == "modify" && c.Index != null)
                target.RawData![ParseIndex(c.Index)] = value.RawData!.Single();
            else
                throw new NotSupportedException(
                    $"Unsupported BMG operation {c.Operation}/{c.Section}."
                );
        }
    }

    private static int U16(byte[] b, int p)
    {
        return BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(p, 2));
    }

    private static int U32(byte[] b, int p)
    {
        return checked((int)BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(p, 4)));
    }

    private static void W16(byte[] b, int p, int v)
    {
        BinaryPrimitives.WriteUInt16BigEndian(b.AsSpan(p, 2), checked((ushort)v));
    }

    private static void W32(byte[] b, int p, int v)
    {
        BinaryPrimitives.WriteUInt32BigEndian(b.AsSpan(p, 4), checked((uint)v));
    }

    private sealed record Layout(
        byte[] Header,
        List<byte[]> Sections,
        int Count,
        int Stride,
        string EncodingName,
        int End
    );

    private static string Tag(byte[] b)
    {
        return Encoding.ASCII.GetString(b, 0, 4);
    }

    private static Layout Inspect(byte[] b, int limit)
    {
        if (b.Length > limit || b.Length < 32 || !b.AsSpan(0, 8).SequenceEqual("MESGbmg1"u8))
            throw new InvalidDataException("Invalid BMG header or size.");
        string enc;
        switch (U32(b, 16))
        {
            case 0x01000000:
                enc = "iso-8859-1";
                break;
            case 0x03000000:
                enc = "shift-jis";
                break;
            default:
                throw new NotSupportedException("Unsupported BMG encoding.");
        }
        int n = U32(b, 12),
            p = 32;
        if (n < 3 || n > (b.Length - 32) / 8)
            throw new InvalidDataException("Invalid BMG section count.");
        var sections = new List<byte[]>();
        for (int i = 0; i < n; i++)
        {
            if (p > b.Length - 8)
                throw new InvalidDataException("Truncated section header.");
            int size = U32(b, p + 4);
            if (size < 8)
                throw new InvalidDataException("Invalid section size.");
            if (size > b.Length - p)
            {
                // Retail TP can omit final FLI1 alignment padding.
                // Accept only a complete record payload rounded up to 32 bytes.
                int available = b.Length - p;
                if (
                    i != n - 1
                    || available < 16
                    || size - available >= 32
                    || !b.AsSpan(p, 4).SequenceEqual("FLI1"u8)
                    || 16L + 8L * U16(b, p + 8) != available
                    || ((available + 31L) & ~31L) != size
                )
                    throw new InvalidDataException(
                        $"Invalid section size at 0x{p:X}: declared {size}, available {available}."
                    );
                size = available; // Keep physical bytes; retain original declared section size.
            }
            sections.Add(b.AsSpan(p, size).ToArray());
            p += size;
        }
        if (
            Tag(sections[0]) != "INF1"
            || Tag(sections[1]) != "DAT1"
            || Tag(sections[2]) != "MID1"
            || sections[0].Length < 16
            || sections[2].Length < 16
        )
            throw new InvalidDataException("Expected INF1/DAT1/MID1.");
        int declared = U32(b, 8),
            coreEnd = 32 + sections.Take(3).Sum(x => x.Length);
        // Legacy BmgTools wrote coreEnd rather than total size when flow sections existed.
        if (declared != p && declared != coreEnd && declared != b.Length)
            throw new InvalidDataException("Unexpected BMG declared size.");
        int count = U16(sections[0], 8),
            stride = U16(sections[0], 10);
        if (
            stride < 4
            || 16L + count * (long)stride > sections[0].Length
            || U16(sections[2], 8) != count
            || 16L + 4L * count > sections[2].Length
        )
            throw new InvalidDataException("Invalid message tables.");
        var dat = sections[1];
        for (int i = 0; i < count; i++)
        {
            int offset = U32(sections[0], 16 + i * stride);
            if (offset >= dat.Length - 8)
                throw new InvalidDataException("Message offset outside DAT1.");
            _ = MessageEnd(dat, 8 + offset);
        }
        foreach (var s in sections.Skip(3).Where(s => Tag(s).Contains("FLW")))
            if (s.Length < 16 || 16L + 8L * U16(s, 8) + 2L * U16(s, 10) > s.Length)
                throw new InvalidDataException("Invalid flow table.");
        return new(b[..32], sections, count, stride, enc, p);
    }

    private static int MessageEnd(byte[] dat, int p)
    {
        while (p < dat.Length)
        {
            byte c = dat[p++];
            if (c == 0)
                return p;
            if (c == 0x1a)
            {
                if (p >= dat.Length || dat[p] < 2 || dat[p] - 1 > dat.Length - p)
                    throw new InvalidDataException("Malformed BMG command.");
                p += dat[p] - 1;
            }
        }
        throw new InvalidDataException("Unterminated message.");
    }

    public static List<BMGDataBlock> ReadDocument(byte[] data, int maxBytes = DefaultMaxBytes)
    {
        ArgumentNullException.ThrowIfNull(data);
        _ = Inspect(data, maxBytes);
        return JsonSerializer.Deserialize<List<BMGDataBlock>>(BmgTools.DumpBmg(data))!;
    }

    public static List<BMGDataBlock> ReadDocument(Stream input, int maxBytes = DefaultMaxBytes)
    {
        ArgumentNullException.ThrowIfNull(input);
        using var buffer = new MemoryStream();
        byte[] chunk = new byte[8192];
        int n;
        while ((n = input.Read(chunk, 0, chunk.Length)) > 0)
        {
            if (buffer.Length + n > maxBytes)
                throw new InvalidDataException("BMG exceeds limit.");
            buffer.Write(chunk, 0, n);
        }
        return ReadDocument(buffer.ToArray(), maxBytes);
    }

    private static string Snapshot(object? o)
    {
        return JsonSerializer.Serialize(o, Options);
    }

    private static byte[] Hex(string? value, int length)
    {
        byte[] result = Convert.FromHexString(
            value ?? throw new InvalidDataException("Missing hex data.")
        );
        if (result.Length != length)
            throw new InvalidDataException("Unexpected hex record length.");
        return result;
    }

    private static string Normalize(string line)
    {
        string UppercaseCode(Match match)
        {
            return match.Value.ToUpperInvariant();
        }
        return Regex.Replace(line, @"(?<!\\)\{[0-9a-fA-F]+\}", UppercaseCode);
    }

    private static byte[] EncodeText(BMGDataBlock message, BMGDataBlock metadata, string enc)
    {
        var lines = message.text ?? throw new InvalidDataException("Missing message text.");
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var strict = Encoding.GetEncoding(
            enc,
            EncoderFallback.ExceptionFallback,
            DecoderFallback.ExceptionFallback
        );
        string text = string.Join("\n", lines);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\\' && i + 1 < text.Length && text[i + 1] is '{' or '}')
            {
                i++;
                continue;
            }
            if (c == '{')
            {
                int end = text.IndexOf('}', i + 1);
                if (end < 0)
                    throw new InvalidDataException("Unclosed command.");
                byte[] cmd = Convert.FromHexString(text[(i + 1)..end]);
                if (cmd.Length < 2 || cmd[0] != 0x1a || cmd[1] != cmd.Length)
                    throw new InvalidDataException("Invalid command length or marker.");
                i = end;
                continue;
            }
            if (c is '\0' or '\x1a')
                throw new InvalidDataException("Raw control byte in text.");
            _ = strict.GetBytes(c.ToString());
        }
        // Reuse the existing text serializer on one message; take only its encoded DAT1 payload.
        using var stream = new MemoryStream();
        BmgTools.PackJsonToBmg(Snapshot(new[] { metadata, message }), stream, enc);
        byte[] packed = stream.ToArray();
        var layout = Inspect(packed, DefaultMaxBytes);
        var dat = layout.Sections[1];
        int start = 8 + U32(layout.Sections[0], 16);
        var decoded = ReadDocument(packed)[1].text!;
        if (!decoded.SequenceEqual(lines.Select(Normalize)))
            throw new InvalidDataException("Message text did not round-trip through legacy codec.");
        return dat[start..MessageEnd(dat, start)];
    }

    private static byte[] AlignedSection(byte[] prefix, byte[] payload)
    {
        int length = checked(prefix.Length + payload.Length);
        var b = new byte[checked((length + 31) & ~31)];
        prefix.CopyTo(b, 0);
        payload.CopyTo(b, prefix.Length);
        W32(b, 4, b.Length);
        return b;
    }

    public static byte[] EditBytes(
        byte[] original,
        Action<List<BMGDataBlock>> edit,
        int maxBytes = DefaultMaxBytes
    )
    {
        ArgumentNullException.ThrowIfNull(edit);
        var l = Inspect(original, maxBytes);
        int originalCoreEnd = 32 + l.Sections.Take(3).Sum(x => x.Length);
        var before = ReadDocument(original, maxBytes);
        var after = ReadDocument(original, maxBytes);
        edit(after);
        if (Snapshot(before) == Snapshot(after))
            return original;
        bool structural = Structural.TryGetValue(after, out _);
        int afterCount = after.Count - 1 - (l.Sections.Count - 3);
        if (
            afterCount < 0
            || after.Count == 0
            || Snapshot(after[0]) != Snapshot(before[0])
            || (!structural && after.Count != before.Count)
        )
            throw new NotSupportedException(
                "Unauthorized message/section insertion or metadata header edit."
            );
        if (structural)
            RewriteMessageTables(l, before, after, afterCount, maxBytes);
        else
        {
            var inf = l.Sections[0];
            var dat = l.Sections[1];
            using var appended = new MemoryStream();
            for (int i = 0; i < l.Count; i++)
            {
                var a = after[i + 1];
                var b = before[i + 1];
                if (
                    a.ID != b.ID
                    || a.index != b.index
                    || a.Section != null
                    || a.Data != null
                    || a.RawData != null
                    || a.Attribute_Length != b.Attribute_Length
                    || a.Unknown_MID1_Value != b.Unknown_MID1_Value
                )
                    throw new NotSupportedException("Message identity and structure are fixed.");
                int row = 16 + i * l.Stride;
                Hex(a.attributes, l.Stride - 4).CopyTo(inf, row + 4);
                if (Snapshot(a.text) != Snapshot(b.text))
                {
                    byte[] encoded = EncodeText(a, after[0], l.EncodingName);
                    W32(inf, row, checked(dat.Length - 8 + (int)appended.Length));
                    appended.Write(encoded);
                    if (dat.Length + appended.Length > maxBytes)
                        throw new InvalidDataException("DAT1 exceeds limit.");
                }
            }
            if (appended.Length > 0)
                l.Sections[1] = AlignedSection(dat, appended.ToArray());
        }
        for (int i = 3; i < l.Sections.Count; i++)
        {
            int j = afterCount + 1 + i - 3;
            var a = after[j];
            var b = before[l.Count + 1 + i - 3];
            if (a.Section != b.Section)
                throw new InvalidDataException("Section order changed.");
            if (Snapshot(a) == Snapshot(b))
                continue;
            if (
                a.Section != b.Section
                || a.ID != null
                || a.index != null
                || a.attributes != null
                || a.text != null
            )
                throw new NotSupportedException("Section identity is fixed.");
            byte[] s = l.Sections[i];
            if (a.Section == "FLW1")
            {
                if (a.RawData != null)
                    throw new InvalidDataException("Unexpected raw flow data.");
                var flow = a.Data ?? throw new InvalidDataException("Missing flow data.");
                var rows = flow.flwTable!;
                var indices = flow.flwIndexTable!;
                byte[] prefix = s[..16];
                W16(prefix, 8, rows.Count);
                W16(prefix, 10, indices.Count);
                byte[] payload = rows.SelectMany(x => Hex(x, 8))
                    .Concat(indices.SelectMany(x => Hex(x, 2)))
                    .ToArray();
                int oldUsed = 16 + 8 * U16(s, 8) + 2 * U16(s, 10);
                if (payload.Length == oldUsed - 16)
                {
                    prefix.CopyTo(s, 0);
                    payload.CopyTo(s, 16);
                }
                else
                {
                    var tail = s.AsSpan(oldUsed);
                    byte fill = tail.IsEmpty ? (byte)0 : tail[0];
                    int oldIndices = U16(s, 10);
                    int ordinarySize = checked((oldUsed + 31) & ~31);
                    int extendedSize = checked((oldUsed + oldIndices + 31) & ~31);
                    // Retail TP has an additional byte per index after the u16 table.
                    // Its meaning is not established. Preserve existing bytes and use
                    // zero for appended entries (provisional, requires gameplay testing).
                    if (
                        oldIndices > 0
                        && s.Length == extendedSize
                        && extendedSize > ordinarySize
                        && tail.Length >= oldIndices
                        && tail[..oldIndices].IndexOfAnyExcept((byte)0, (byte)0xFF) < 0
                        && tail[oldIndices..].IndexOfAnyExcept((byte)0) < 0
                    )
                    {
                        if (indices.Count < oldIndices)
                            throw new NotSupportedException(
                                "Cannot shrink FLW1 with an extra index-byte table."
                            );
                        byte[] extended = new byte[checked(payload.Length + indices.Count)];
                        payload.CopyTo(extended, 0);
                        tail[..oldIndices].CopyTo(extended.AsSpan(payload.Length));
                        l.Sections[i] = AlignedSection(prefix, extended);
                        continue;
                    }
                    if (
                        tail.IndexOfAnyExcept((byte)0) >= 0
                        && (
                            tail.Length != ((32 - (oldUsed & 31)) & 31)
                            || tail.IndexOfAnyExcept(fill) >= 0
                        )
                    )
                        throw new NotSupportedException(
                            $"Cannot resize FLW1 with unexplained trailing data. "
                                + $"Section size: 0x{s.Length:X}; rows: {U16(s, 8)}; "
                                + $"indices: {U16(s, 10)}; used: 0x{oldUsed:X}; "
                                + $"tail length: {tail.Length}; expected padding: {((32 - (oldUsed & 31)) & 31)}; "
                                + $"tail (first 64 bytes): {Convert.ToHexString(tail[..Math.Min(tail.Length, 64)])}"
                        );
                    byte[] resized = AlignedSection(prefix, payload);
                    // Preserve uniform alignment fill (including nonzero fill).
                    resized.AsSpan(prefix.Length + payload.Length).Fill(fill);
                    l.Sections[i] = resized;
                }
            }
            else if (a.Section == "FLI1")
            {
                if (a.Data != null)
                    throw new InvalidDataException("Unexpected FLI1 flow data.");
                var raw = a.RawData ?? throw new InvalidDataException("Missing FLI1 records.");
                var old = b.RawData!;
                if (raw.Length != old.Length)
                    throw new NotSupportedException("FLI1 resize unsupported.");
                byte[] payload = raw.SelectMany((x, k) => Hex(x, old[k].Length / 2)).ToArray();
                payload.CopyTo(s, 8);
            }
            else
                throw new NotSupportedException($"Cannot edit opaque section {a.Section}.");
        }
        int size = checked(32 + l.Sections.Sum(x => x.Length));
        int total = checked(size + original.Length - l.End);
        if (total > maxBytes)
            throw new InvalidDataException("BMG replacement exceeds limit.");
        byte[] output = new byte[total];
        l.Header.CopyTo(output, 0);
        W32(output, 8, size);
        // Preserve the retail core-only header convention for the short final FLI1.
        var last = l.Sections[^1];
        if (
            Tag(last) == "FLI1"
            && U32(last, 4) > last.Length
            && U32(original, 8) == originalCoreEnd
        )
            W32(output, 8, 32 + l.Sections.Take(3).Sum(x => x.Length));
        int p = 32;
        foreach (var s in l.Sections)
        {
            s.CopyTo(output, p);
            p += s.Length;
        }
        original.AsSpan(l.End).CopyTo(output.AsSpan(p));
        var verify = ReadDocument(output, maxBytes);
        if (verify.Count != after.Count)
            throw new InvalidDataException("BMG round-trip count mismatch.");
        for (int i = 1; i <= afterCount; i++)
            if (
                verify[i].index != after[i].index
                || verify[i].ID != after[i].ID
                || !string.Equals(
                    verify[i].attributes,
                    after[i].attributes,
                    StringComparison.OrdinalIgnoreCase
                )
                || !verify[i].text!.SequenceEqual(after[i].text!.Select(Normalize))
            )
                throw new InvalidDataException("BMG round-trip verification failed.");
        for (int i = afterCount + 1; i < after.Count; i++)
        {
            var a = after[i];
            var v = verify[i];
            if (a.Section != v.Section)
                throw new InvalidDataException("Section order changed.");
            if (a.Section == "FLW1")
            {
                if (
                    !a.Data!.flwTable!.SequenceEqual(
                        v.Data!.flwTable!,
                        StringComparer.OrdinalIgnoreCase
                    )
                    || !a.Data.flwIndexTable!.SequenceEqual(
                        v.Data.flwIndexTable!,
                        StringComparer.OrdinalIgnoreCase
                    )
                )
                    throw new InvalidDataException("Flow round-trip failed.");
            }
            else if (
                a.RawData != null
                && !a.RawData.SequenceEqual(v.RawData!, StringComparer.OrdinalIgnoreCase)
            )
                throw new InvalidDataException("Raw section round-trip failed.");
        }
        return output;
    }
}
