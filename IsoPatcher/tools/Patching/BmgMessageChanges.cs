using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace RarcTools.Patching;

public sealed partial class MessagePatcher
{
    // Only explicit wire operations authorize structural changes. Arbitrary callbacks
    // still cannot rewrite existing message identities.
    private static readonly ConditionalWeakTable<List<BMGDataBlock>, object> Structural = new();

    private static uint MidId(string? value)
    {
        var parts = value?.Split(',');
        if (
            parts == null
            || parts.Length != 2
            || !uint.TryParse(
                parts[0].Trim(),
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out uint id
            )
            || id > 0xffffff
            || !byte.TryParse(
                parts[1].Trim(),
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out byte sub
            )
        )
            throw new InvalidDataException("Invalid MID1 ID.");
        return (id << 8) | sub;
    }

    private static string FormatMid(uint id)
    {
        return FormattableString.Invariant($"{id >> 8}, {(byte)id}");
    }

    private static List<BMGDataBlock> MessageRows(List<BMGDataBlock> d)
    {
        return d.Skip(1).TakeWhile(x => x.Section == null).ToList();
    }

    private static void ApplyMessageChange(List<BMGDataBlock> d, BMGChange c)
    {
        if (
            (c.Index == null) == (c.MessageId == null)
            || c.ChangeData.ValueKind != JsonValueKind.Object
        )
            throw new InvalidDataException(
                "Expected exactly one BMG message selector and data object."
            );
        var rows = MessageRows(d);
        var fields = new HashSet<string>(StringComparer.Ordinal);
        foreach (var prop in c.ChangeData.EnumerateObject())
        {
            if (!fields.Add(prop.Name))
                throw new InvalidDataException("Duplicate BMG field.");
            if (
                c.Operation == "remove"
                && prop.Name == "allowIndexShift"
                && prop.Value.ValueKind is JsonValueKind.True or JsonValueKind.False
            )
                continue;
            if (c.Operation is not ("add" or "modify"))
                throw new InvalidDataException("Invalid BMG operation.");
            if (
                prop.Name == "text"
                && prop.Value.ValueKind == JsonValueKind.Array
                && prop.Value.GetArrayLength() > 0
                && prop.Value.EnumerateArray()
                    .All(x =>
                        x.ValueKind == JsonValueKind.String
                        && !x.GetString()!.Contains('\0')
                        && !x.GetString()!.Contains('\x1a')
                    )
            )
                continue;
            if (prop.Name == "attributes" && prop.Value.ValueKind == JsonValueKind.String)
            {
                _ = Hex(prop.Value.GetString(), d[0].Attribute_Length - 4);
                continue;
            }
            throw new InvalidDataException("Invalid BMG field: " + prop.Name);
        }
        var matches =
            c.MessageId != null
                ? rows.Where(x => MidId(x.ID) == MidId(c.MessageId)).ToList()
                : rows.Where(x => ParseIndex(x.index!) == ParseIndex(c.Index!)).ToList();
        if (c.Operation == "add")
        {
            if (
                c.MessageId == null
                || matches.Count != 0
                || rows.Count >= ushort.MaxValue
                || !fields.SetEquals(new[] { "text", "attributes" })
            )
                throw new InvalidDataException("Invalid or duplicate new BMG message.");
            var value = c.ChangeData.Deserialize<BMGDataBlock>()!;
            value.ID = FormatMid(MidId(c.MessageId));
            value.index = $"0x{rows.Count:X}";
            d.Insert(rows.Count + 1, value);
            Structural.GetValue(d, _ => new object());
            return;
        }
        if (matches.Count != 1)
            throw new InvalidDataException("Missing or ambiguous BMG message.");
        var target = matches[0];
        if (c.Operation == "modify" && fields.Count > 0)
        {
            var value = c.ChangeData.Deserialize<BMGDataBlock>()!;
            if (value.text != null)
                target.text = value.text;
            if (value.attributes != null)
                target.attributes = value.attributes;
            return;
        }
        if (c.Operation != "remove")
            throw new InvalidDataException("Invalid BMG operation.");
        bool allowShift =
            c.ChangeData.TryGetProperty("allowIndexShift", out var v) && v.GetBoolean();
        if (target != rows[^1] && !allowShift)
            throw new InvalidDataException(
                "Removal would shift message indices; explicit allowIndexShift required."
            );
        d.Remove(target);
        rows = MessageRows(d);
        for (int i = 0; i < rows.Count; i++)
            rows[i].index = $"0x{i:X}";
        Structural.GetValue(d, _ => new object());
    }

    private static byte[] ResizeMessageTable(byte[] old, int oldUsed, byte[] payload, int count)
    {
        var tail = old.AsSpan(oldUsed);
        byte fill = tail.IsEmpty ? (byte)0 : tail[0];
        if (tail.Length != ((32 - (oldUsed & 31)) & 31) || tail.IndexOfAnyExcept(fill) >= 0)
            throw new NotSupportedException(
                "Cannot resize message table with unexplained trailing data."
            );
        byte[] prefix = old[..16];
        W16(prefix, 8, count);
        var output = AlignedSection(prefix, payload);
        output.AsSpan(16 + payload.Length).Fill(fill);
        return output;
    }

    private static void RewriteMessageTables(
        Layout l,
        List<BMGDataBlock> before,
        List<BMGDataBlock> after,
        int count,
        int maxBytes
    )
    {
        if (count < 0 || count > ushort.MaxValue)
            throw new InvalidDataException("Invalid BMG count.");
        if ((long)count * l.Stride + 16 > maxBytes || (long)count * 4 + 16 > maxBytes)
            throw new InvalidDataException("Message tables exceed limit.");
        var originalRows = before.Skip(1).Take(l.Count).ToArray();
        var oldIds = new Dictionary<uint, int>();
        for (int i = 0; i < originalRows.Length; i++)
            if (!oldIds.TryAdd(MidId(originalRows[i].ID), i))
                throw new InvalidDataException(
                    "Ambiguous original MID1 IDs; structural edit rejected."
                );
        var seen = new HashSet<uint>();
        byte[] inf = l.Sections[0],
            mid = l.Sections[2],
            dat = l.Sections[1];
        byte[] newInf = new byte[checked(count * l.Stride)],
            newMid = new byte[checked(count * 4)];
        using var appended = new MemoryStream();
        for (int i = 0; i < count; i++)
        {
            var a = after[i + 1];
            uint id = MidId(a.ID);
            if (
                !seen.Add(id)
                || a.index != $"0x{i:X}"
                || a.Section != null
                || a.Data != null
                || a.RawData != null
                || a.Attribute_Length != 0
                || a.Unknown_MID1_Value != null
            )
                throw new InvalidDataException("Invalid message structure.");
            int row = i * l.Stride;
            bool existing = oldIds.TryGetValue(id, out int old);
            if (existing)
                inf.AsSpan(16 + old * l.Stride, l.Stride).CopyTo(newInf.AsSpan(row));
            Hex(a.attributes, l.Stride - 4).CopyTo(newInf, row + 4);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(
                newMid.AsSpan(i * 4, 4),
                id
            );
            if (!existing || Snapshot(a.text) != Snapshot(originalRows[old].text))
            {
                if (a.text == null)
                    throw new InvalidDataException("Missing message text.");
                byte[] encoded = EncodeText(a, after[0], l.EncodingName);
                W32(newInf, row, checked(dat.Length - 8 + (int)appended.Length));
                appended.Write(encoded);
                if (dat.Length + appended.Length > maxBytes)
                    throw new InvalidDataException("DAT1 exceeds limit.");
            }
        }
        l.Sections[0] = ResizeMessageTable(inf, 16 + l.Count * l.Stride, newInf, count);
        l.Sections[2] = ResizeMessageTable(mid, 16 + l.Count * 4, newMid, count);
        if (appended.Length > 0)
            l.Sections[1] = AlignedSection(dat, appended.ToArray());
    }
}
