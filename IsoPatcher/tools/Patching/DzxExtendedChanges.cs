using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace RarcTools.Patching;

// Optional selectors for the dynamic definitions. Legacy ID matching (including
// Malo Mart parameter sums and remove-all semantics) remains in StagePatcher.
internal static class DzxExtendedChanges
{
    public static bool TryApply(JsonArray document, DZXChange change)
    {
        string tag = change.DataBlock ?? throw new InvalidDataException("Missing DZX data block.");
        bool scalar =
            tag.Length == 4
            && tag.StartsWith("MEM", StringComparison.Ordinal)
            && (tag[3] is >= '0' and <= '9' or >= 'a' and <= 'e');
        bool complex =
            tag == "MPAT"
            || tag.Length == 4
                && tag.StartsWith("MPA", StringComparison.Ordinal)
                && (tag[3] is >= '0' and <= '9' or >= 'a' and <= 'e');

        if (change.Operation == "modifyChunk")
        {
            if (!complex || change.ID != null || change.EntryIndex.HasValue)
                throw new InvalidDataException("Invalid DZX complex chunk selector.");
            foreach (var chunk in document)
            {
                if (chunk?["Tag"]?.GetValue<string>() != tag)
                    continue;
                if (chunk["Entries"] is not JsonObject target)
                    throw new InvalidDataException("Expected complex DZX chunk.");
                Merge(target, change.Data);
                return true;
            }
            throw new KeyNotFoundException("DZX chunk not found: " + tag);
        }

        if (change.EntryIndex is int index)
        {
            if (change.ID != null || change.Operation is not ("modify" or "remove"))
                throw new InvalidDataException("Invalid DZX index selector.");
            var entries = StagePatcher.GetEntries(document, tag);
            if (index < 0 || index >= entries.Count)
                throw new InvalidDataException(
                    "DZX entry index out of range: " + tag + "/" + index
                );
            if (change.Operation == "remove")
            {
                if (change.Data.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null))
                    throw new InvalidDataException("Remove must not have data.");
                entries.RemoveAt(index);
            }
            else if (scalar)
                entries[index] = Word(change.Data);
            else
            {
                if (entries[index] is not JsonObject target)
                    throw new InvalidDataException("Expected DZX entry object.");
                Merge(target, change.Data);
            }
            return true;
        }

        // No legacy class mapping is required for adding to a decoded flat
        // chunk. Retain the original branch for all existing mapped additions.
        if (change.Operation == "add" && (scalar || DZX.GetEntryType(tag) == null))
        {
            if (complex || change.ID != null)
                throw new InvalidDataException("Invalid DZX add target.");
            var entries = StagePatcher.GetEntries(document, tag);
            if (scalar)
                entries.Add(Word(change.Data));
            else
            {
                if (change.Data.ValueKind != JsonValueKind.Object)
                    throw new InvalidDataException("Add requires an object.");
                entries.Add(JsonNode.Parse(change.Data.GetRawText()));
            }
            return true;
        }
        return false;
    }

    private static JsonNode Word(JsonElement data)
    {
        if (data.ValueKind != JsonValueKind.Number || !data.TryGetUInt32(out _))
            throw new InvalidDataException("MEM requires an unsigned word.");
        return JsonNode.Parse(data.GetRawText())!;
    }

    private static void Merge(JsonObject target, JsonElement data)
    {
        if (data.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Modify requires an object.");
        var names = new HashSet<string>(StringComparer.Ordinal);
        // Validate the entire field set before mutation.
        foreach (var property in data.EnumerateObject())
            if (!target.ContainsKey(property.Name) || !names.Add(property.Name))
                throw new InvalidDataException("Unknown or duplicate DZX field: " + property.Name);
        if (names.Count == 0)
            throw new InvalidDataException("Empty DZX modification.");
        foreach (var property in data.EnumerateObject())
            target[property.Name] = JsonNode.Parse(property.Value.GetRawText());
    }
}
