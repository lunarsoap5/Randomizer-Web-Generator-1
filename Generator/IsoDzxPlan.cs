using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TPRandomizer
{
    public sealed record IsoDzxOption(
        string Operation,
        string DataBlock,
        string ID,
        int? EntryIndex,
        JsonElement Data
    )
    {
        // Serialize immediately: later mutations to caller-owned dictionaries cannot
        // change an already authored operation.
        public static IsoDzxOption Add(string tag, object data)
        {
            return new("add", tag, null, null, JsonSerializer.SerializeToElement(data));
        }

        public static IsoDzxOption Modify(string tag, string id, object data)
        {
            return new("modify", tag, id, null, JsonSerializer.SerializeToElement(data));
        }

        public static IsoDzxOption Remove(string tag, string id)
        {
            return new("remove", tag, id, null, default);
        }

        public static IsoDzxOption ModifyAt(string tag, int index, object data)
        {
            return new("modify", tag, null, index, JsonSerializer.SerializeToElement(data));
        }

        public static IsoDzxOption RemoveAt(string tag, int index)
        {
            return new("remove", tag, null, index, default);
        }

        public static IsoDzxOption ModifyChunk(string tag, object data)
        {
            return new("modifyChunk", tag, null, null, JsonSerializer.SerializeToElement(data));
        }
    }

    public sealed class IsoDzxPlan
    {
        private readonly List<object> groups = new();
        private readonly HashSet<string> itemTargets = new(StringComparer.OrdinalIgnoreCase);
        public int OperationCount { get; private set; }

        // Correspond to LibStage's decode AND encode dispatch tables. Exact tags
        // take precedence; normalized layer suffixes are 0-9 and a-e.
        private static readonly HashSet<string> Tags = new(StringComparer.Ordinal)
        {
            "STAG",
            "EVLY",
            "RPPN",
            "RPAT",
            "MULT",
            "PLYR",
            "CAMR",
            "RCAM",
            "ACTR",
            "TGOB",
            "RTBL",
            "AROB",
            "RARO",
            "SCLS",
            "TGSC",
            "PPNT",
            "SCOB",
            "FILI",
            "Door",
            "TGDR",
            "REVT",
            "SOND",
            "SON0",
            "LGT0",
            "LGTV",
            "Env0",
            "Col0",
            "PAL0",
            "VRB0",
            "Doo0",
            "SCO0",
            "ACT0",
            "TRE0",
            "TRES",
            "LBNK",
            "MEM0",
            "MEC0",
            "MPAT",
            "MPA0",
        };

        private static string Normalize(string tag)
        {
            if (tag == null || tag.Length != 4)
                throw new InvalidDataException("Invalid DZX tag.");
            if (Tags.Contains(tag))
                return tag;
            char layer = tag[3];
            string normalized = tag[..3] + "0";
            if (
                (layer >= '0' && layer <= '9' || layer >= 'a' && layer <= 'e')
                && Tags.Contains(normalized)
            )
                return normalized;
            throw new InvalidDataException("Unsupported DZX tag: " + tag);
        }

        public static string Stage(string stage)
        {
            return ValidatePath("res/Stage/" + stage + "/STG_00.arc");
        }

        public static string Room(string stage, int room)
        {
            if (room < 0 || room > 99)
                throw new InvalidDataException("Invalid room number.");
            return ValidatePath(
                "res/Stage/"
                    + stage
                    + "/R"
                    + room.ToString("D2", CultureInfo.InvariantCulture)
                    + "_00.arc"
            );
        }

        private static string ValidatePath(string path)
        {
            if (
                path == null
                || path.Length > 512
                || !Regex.IsMatch(
                    path,
                    @"\Ares/Stage/[A-Za-z0-9_]+/(?:R[0-9]+_00|STG_00)(?:\.arc)?\z"
                )
            )
                throw new InvalidDataException("Invalid stage archive path.");
            return path;
        }

        private static bool NamedTag(string tag, string normalized)
        {
            return tag is "TRES" or "PLYR" or "ACTR" or "SCOB" or "Door"
                || normalized is "ACT0" or "SCO0" or "Doo0";
        }

        private static bool ValidId(string id)
        {
            return !string.IsNullOrWhiteSpace(id) && id.Length <= 256 && !id.Any(char.IsControl);
        }

        private static void ValidateObject(JsonElement data)
        {
            if (data.ValueKind != JsonValueKind.Object || !data.EnumerateObject().Any())
                throw new InvalidDataException("Expected nonempty DZX data object.");
            ValidateValue(data);
        }

        private static void ValidateValue(JsonElement data)
        {
            if (data.ValueKind == JsonValueKind.Object)
            {
                var names = new HashSet<string>(StringComparer.Ordinal);
                foreach (var p in data.EnumerateObject())
                {
                    if (
                        string.IsNullOrWhiteSpace(p.Name)
                        || p.Name.Any(char.IsControl)
                        || !names.Add(p.Name)
                    )
                        throw new InvalidDataException("Invalid or duplicate DZX field.");
                    ValidateValue(p.Value);
                }
            }
            else if (data.ValueKind == JsonValueKind.Array)
                foreach (var item in data.EnumerateArray())
                    ValidateValue(item);
            else if (
                data.ValueKind
                is not (
                    JsonValueKind.Number
                    or JsonValueKind.String
                    or JsonValueKind.True
                    or JsonValueKind.False
                )
            )
                throw new InvalidDataException("Invalid DZX field value.");
        }

        private static void Validate(IsoDzxOption o)
        {
            if (o == null)
                throw new InvalidDataException("Missing DZX option.");
            string tag = Normalize(o.DataBlock);
            bool complex = tag is "MPAT" or "MPA0";
            bool scalar = tag == "MEM0";
            bool index = o.EntryIndex.HasValue;
            bool id = o.ID != null;
            if (
                index && (o.EntryIndex.Value < 0 || o.EntryIndex.Value >= 65536)
                || id && (!ValidId(o.ID) || !NamedTag(o.DataBlock, tag))
                || index && id
            )
                throw new InvalidDataException("Invalid DZX selector.");
            switch (o.Operation)
            {
                case "modifyChunk" when complex && !id && !index:
                    ValidateObject(o.Data);
                    return;
                case "add" when !complex && !id && !index:
                case "modify" when !complex && (id || index):
                    if (scalar)
                    {
                        if (o.Data.ValueKind != JsonValueKind.Number || !o.Data.TryGetUInt32(out _))
                            throw new InvalidDataException("MEM requires an unsigned word.");
                    }
                    else
                        ValidateObject(o.Data);
                    return;
                case "remove"
                    when !complex && (id || index) && o.Data.ValueKind == JsonValueKind.Undefined:
                    return;
                default:
                    throw new InvalidDataException("Invalid DZX operation or selector.");
            }
        }

        public void Add(string archive, IsoDzxOption option)
        {
            AddGroup(archive, option);
        }

        public void AddGroup(string archive, params IsoDzxOption[] options)
        {
            ValidatePath(archive);
            if (options == null || options.Length == 0)
                throw new InvalidDataException("Empty DZX group.");
            var snapshot = options.ToArray();
            foreach (var o in snapshot)
                Validate(o);
            int count = checked(OperationCount + snapshot.Length);
            var changes = new Dictionary<string, object>[snapshot.Length];
            for (int i = 0; i < snapshot.Length; i++)
            {
                var o = snapshot[i];
                var wire = new Dictionary<string, object>
                {
                    ["Operation"] = o.Operation,
                    ["DataBlock"] = o.DataBlock,
                };
                if (o.ID != null)
                    wire.Add("ID", o.ID);
                if (o.EntryIndex.HasValue)
                    wire.Add("EntryIndex", o.EntryIndex.Value);
                if (o.Data.ValueKind != JsonValueKind.Undefined)
                    wire.Add("Data", o.Data.Clone());
                changes[i] = wire;
            }
            groups.Add(new { FilePath = archive, Changes = changes });
            OperationCount = count;
        }

        public static int ResolveItem(int checkId, IReadOnlyDictionary<int, int> placements)
        {
            if (
                placements == null
                || !placements.TryGetValue(checkId, out int item)
                || item < 0
                || item > 255
            )
                throw new InvalidDataException("Missing or invalid item placement.");
            return item;
        }

        // New metadata can bind an explicit index and field without translating
        // an old runtime actor hash. Field validity is checked by the real codec.
        public void AddItemAt(
            string archive,
            string tag,
            int index,
            string field,
            int checkId,
            IReadOnlyDictionary<int, int> placements
        )
        {
            ValidatePath(archive);
            if (string.IsNullOrWhiteSpace(field) || field.Any(char.IsControl))
                throw new InvalidDataException("Invalid stage item field.");
            string path = archive.EndsWith(".arc", StringComparison.OrdinalIgnoreCase)
                ? archive[..^4]
                : archive;
            string key =
                path + "|" + tag + "|index:" + index.ToString(CultureInfo.InvariantCulture);
            if (itemTargets.Contains(key))
                throw new InvalidDataException("Duplicate stage item target.");
            Add(
                archive,
                IsoDzxOption.ModifyAt(
                    tag,
                    index,
                    new Dictionary<string, int> { [field] = ResolveItem(checkId, placements) }
                )
            );
            itemTargets.Add(key);
        }

        public void AddItem(IsoStageItemBinding binding, IReadOnlyDictionary<int, int> placements)
        {
            if (binding == null)
                throw new InvalidDataException("Missing stage item binding.");
            int item = ResolveItem(binding.CheckId, placements);
            ValidatePath(binding.FilePath);
            string field;
            switch (binding.Field)
            {
                case IsoStageItemField.ChestItem when binding.DataBlock == "TRES":
                    field = "Item";
                    break;
                case IsoStageItemField.ActorParam3
                    when Regex.IsMatch(binding.DataBlock ?? "", @"\AACT[R0-9a-e]\z"):
                    field = "param_3";
                    break;
                default:
                    throw new InvalidDataException("Invalid stage item field.");
            }
            if (!ValidId(binding.ID))
                throw new InvalidDataException("Invalid stage item ID.");
            string path = binding.FilePath.EndsWith(".arc", StringComparison.OrdinalIgnoreCase)
                ? binding.FilePath[..^4]
                : binding.FilePath;
            string key = path + "|" + binding.DataBlock + "|" + binding.ID;
            if (itemTargets.Contains(key))
                throw new InvalidDataException("Duplicate stage item target.");
            Add(
                binding.FilePath,
                IsoDzxOption.Modify(
                    binding.DataBlock,
                    binding.ID,
                    new Dictionary<string, int> { [field] = item }
                )
            );
            itemTargets.Add(key);
        }

        public string BuildJson()
        {
            string json = JsonSerializer.Serialize(groups);
            if (Encoding.UTF8.GetByteCount(json) > IsoGenerationData.MaxJsonBytes)
                throw new InvalidDataException("Patch section exceeds contract size.");
            return json;
        }
    }
}
