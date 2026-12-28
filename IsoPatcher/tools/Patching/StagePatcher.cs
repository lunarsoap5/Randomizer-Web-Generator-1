using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace RarcTools.Patching;

/// <summary>Uses the existing LibStage JSON representation without temporary files.
/// One callback is one archive commit. Unknown chunks are rejected, never silently dropped.</summary>
public sealed class StagePatcher
{
    public const string StageMember = "dzs/stage.dzs";
    public const string RoomMember = "dzr/room.dzr";
    private readonly IsoPatcher patcher;
    private readonly int maxBytes;

    public StagePatcher(IsoPatcher patcher, int maxBytes = LibStage.DefaultMaxDZXBytes)
    {
        ArgumentNullException.ThrowIfNull(patcher);
        if (maxBytes < 4)
            throw new ArgumentOutOfRangeException(nameof(maxBytes));
        this.patcher = patcher;
        this.maxBytes = maxBytes;
    }

    public static string StageArchive(string stage)
    {
        return $"res/Stage/{ValidateStage(stage)}/STG_00.arc";
    }

    public static string RoomArchive(string stage, int room)
    {
        if (room < 0 || room > 99)
            throw new ArgumentOutOfRangeException(nameof(room));
        return $"res/Stage/{ValidateStage(stage)}/R{room.ToString("D2", CultureInfo.InvariantCulture)}_00.arc";
    }

    private static string ValidateStage(string stage)
    {
        if (string.IsNullOrEmpty(stage))
            throw new ArgumentException("Invalid stage name.", nameof(stage));
        foreach (char character in stage)
        {
            if (!char.IsAsciiLetterOrDigit(character) && character != '_')
                throw new ArgumentException("Invalid stage name.", nameof(stage));
        }
        return stage;
    }

    private static bool IsRoom(string memberPath)
    {
        if (memberPath.EndsWith(".dzr", StringComparison.OrdinalIgnoreCase))
            return true;
        if (memberPath.EndsWith(".dzs", StringComparison.OrdinalIgnoreCase))
            return false;
        throw new ArgumentException("Expected a .dzs or .dzr member.", nameof(memberPath));
    }

    public JsonArray ReadStage(string stage)
    {
        return Read(StageArchive(stage), StageMember);
    }

    public JsonArray ReadRoom(string stage, int room)
    {
        return Read(RoomArchive(stage, room), RoomMember);
    }

    public JsonArray Read(string archivePath, string memberPath, bool roomStage = false)
    {
        bool room = IsRoom(memberPath);
        return LibStage.ReadDocument(
            patcher.ReadArchiveMember(archivePath, memberPath),
            roomStage,
            room,
            maxBytes
        );
    }

    public IsoPatcher.PatchResult ModifyStage(string stage, Action<JsonArray> edit)
    {
        return Modify(StageArchive(stage), StageMember, edit);
    }

    public IsoPatcher.PatchResult ModifyRoom(string stage, int room, Action<JsonArray> edit)
    {
        return Modify(RoomArchive(stage, room), RoomMember, edit);
    }

    public IsoPatcher.PatchResult Modify(
        string archivePath,
        string memberPath,
        Action<JsonArray> edit,
        bool roomStage = false,
        RarcCompression compression = RarcCompression.Preserve
    )
    {
        ArgumentNullException.ThrowIfNull(edit);
        bool room = IsRoom(memberPath);
        byte[] EditDocument(byte[] bytes)
        {
            return EditBytes(bytes, edit, roomStage, room, maxBytes);
        }
        return patcher.ModifyArchiveMember(archivePath, memberPath, EditDocument, compression);
    }

    public static byte[] EditBytes(
        byte[] bytes,
        Action<JsonArray> edit,
        bool roomStage = false,
        bool roomFile = true,
        int maxBytes = LibStage.DefaultMaxDZXBytes
    )
    {
        ArgumentNullException.ThrowIfNull(edit);
        var document = LibStage.ReadDocument(bytes, roomStage, roomFile, maxBytes);
        var original = document.DeepClone();
        edit(document);
        if (JsonNode.DeepEquals(original, document))
            return (byte[])bytes.Clone();
        return LibStage.WriteDocument(document, roomStage, roomFile, maxBytes);
    }

    /// <summary>Apply one existing JSONC DZXPatch definition as a single archive edit.
    /// The original Program.cs uses parameter-sum IDs for modifications in Malo Mart.
    /// Fail fast rather than silently ignoring a missing target or unsupported operation.</summary>
    public IsoPatcher.PatchResult ApplyPatch(
        DZXPatch definition,
        RarcCompression compression = RarcCompression.Preserve
    )
    {
        ArgumentNullException.ThrowIfNull(definition);
        string path = definition.FilePath
            ?? throw new InvalidDataException("Missing DZX patch path.");
        path = path.Replace('\\', '/');
        if (!path.EndsWith(".arc", StringComparison.OrdinalIgnoreCase))
            path += ".arc";
        bool stage = path.Contains("STG_00", StringComparison.Ordinal);
        bool paramIds = path.Contains("R_SP109/R03", StringComparison.Ordinal);
        var changes = definition.Changes ?? throw new InvalidDataException("Missing DZX changes.");
        void EditDocument(JsonArray document)
        {
            ApplyChanges(document, changes, paramIds);
        }
        return Modify(
            path,
            stage ? StageMember : RoomMember,
            EditDocument,
            compression: compression
        );
    }

    public static void ApplyChanges(
        JsonArray document,
        IEnumerable<DZXChange> changes,
        bool useParamIds = false
    )
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(changes);
        foreach (var change in changes)
        {
            if (DzxExtendedChanges.TryApply(document, change))
                continue;
            string tag = change.DataBlock
                ?? throw new InvalidDataException("Missing DZX data block.");
            if (DZX.GetEntryType(tag) == null)
                throw new NotSupportedException("No legacy entry mapping for: " + tag);
            var entries = GetEntries(document, tag);
            if (change.Operation == "add")
            {
                if (change.Data.ValueKind != JsonValueKind.Object)
                    throw new InvalidDataException("Add requires an object.");
                entries.Add(JsonNode.Parse(change.Data.GetRawText()));
                continue;
            }
            if (change.Operation is not ("modify" or "remove"))
                throw new NotSupportedException("Unsupported DZX operation: " + change.Operation);
            if (string.IsNullOrEmpty(change.ID))
                throw new InvalidDataException("Missing DZX entry ID.");
            bool Match(JsonNode? node)
            {
                var element = JsonSerializer.SerializeToElement(node);

                string id = PatchFunctions.GetEntryID(element);

                if (id == change.ID)
                    return true;

                // Check for a parameter-qualified identifier.
                if (change.ID.StartsWith(id + ",", StringComparison.Ordinal))
                {
                    return PatchFunctions.GetEntryParamID(element) == change.ID;
                }

                return false;
            }
            if (change.Operation == "remove")
            {
                int removed = 0;
                for (int i = entries.Count - 1; i >= 0; i--)
                    if (Match(entries[i]))
                    {
                        entries.RemoveAt(i);
                        removed++;
                    }
                if (removed == 0)
                    throw new KeyNotFoundException("DZX entry not found: " + change.ID);
            }
            else
            {
                var matches = entries.Where(Match).ToList();
                if (matches.Count != 1)
                    throw new InvalidDataException(
                        "Expected one DZX entry for: " + change.ID + "; found " + matches.Count
                    );
                if (change.Data.ValueKind != JsonValueKind.Object)
                    throw new InvalidDataException("Modify requires an object.");
                var target = matches[0]!.AsObject();
                // Merge the fields directly; unlike a typed projection this retains every decoded field.
                foreach (var property in change.Data.EnumerateObject())
                {
                    if (!target.ContainsKey(property.Name))
                        throw new InvalidDataException("Unknown DZX field: " + property.Name);
                    target[property.Name] = JsonNode.Parse(property.Value.GetRawText());
                }
            }
        }
    }

    public static JsonArray GetEntries(JsonArray document, string tag)
    {
        ArgumentNullException.ThrowIfNull(document);
        foreach (var chunk in document)
            if (chunk?["Tag"]?.GetValue<string>() == tag)
                return chunk["Entries"] as JsonArray
                    ?? throw new InvalidOperationException(
                        "Chunk does not contain a flat entry array: " + tag
                    );
        throw new KeyNotFoundException("DZX chunk not found: " + tag);
    }
}
