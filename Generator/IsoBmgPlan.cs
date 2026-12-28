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
    public sealed record IsoBmgOption(
        string Operation,
        string Index,
        string MessageId,
        JsonElement Data,
        string Section = null
    )
    {
        private static JsonElement Edit(string[] text, string attributes)
        {
            var values = new Dictionary<string, object>();
            if (text != null)
                values.Add("text", text);
            if (attributes != null)
                values.Add("attributes", attributes);
            return JsonSerializer.SerializeToElement(values);
        }

        public static IsoBmgOption ModifyAt(
            string index,
            string[] text = null,
            string attributes = null
        )
        {
            return new("modify", index, null, Edit(text, attributes));
        }

        public static IsoBmgOption ModifyId(
            uint id,
            byte subId,
            string[] text = null,
            string attributes = null
        )
        {
            return new("modify", null, Id(id, subId), Edit(text, attributes));
        }

        public static IsoBmgOption Add(uint id, byte subId, string[] text, string attributes)
        {
            return new("add", null, Id(id, subId), Edit(text, attributes));
        }

        public static IsoBmgOption RemoveAt(string index, bool allowIndexShift = false)
        {
            return new(
                "remove",
                index,
                null,
                JsonSerializer.SerializeToElement(new { allowIndexShift })
            );
        }

        public static IsoBmgOption RemoveId(uint id, byte subId, bool allowIndexShift = false)
        {
            return new(
                "remove",
                null,
                Id(id, subId),
                JsonSerializer.SerializeToElement(new { allowIndexShift })
            );
        }

        // FLW1 rows are 8 bytes; branch/index rows are 2 bytes.
        // These are raw binary records, not interpreted flow opcodes.
        public static IsoBmgOption AppendFlow(string[] rows = null, string[] indices = null)
        {
            return new("add", null, null, FlowData(rows, indices), "FLW1");
        }

        public static IsoBmgOption ModifyFlow(
            string index,
            string row = null,
            string branchIndex = null
        )
        {
            string[] rows = row == null ? null : new[] { row };
            string[] indices = branchIndex == null ? null : new[] { branchIndex };
            return new("modify", index, null, FlowData(rows, indices), "FLW1");
        }

        public static IsoBmgOption ModifyFlowEntry(string index, string rawRecord)
        {
            return new(
                "modify",
                index,
                null,
                JsonSerializer.SerializeToElement(new { RawData = new[] { rawRecord } }),
                "FLI1"
            );
        }

        private static JsonElement FlowData(string[] rows, string[] indices)
        {
            var values = new Dictionary<string, object>();
            if (rows != null)
                values.Add("flwTable", rows);
            if (indices != null)
                values.Add("flwIndexTable", indices);
            return JsonSerializer.SerializeToElement(new { Data = values });
        }

        internal static string Id(uint id, byte subId)
        {
            if (id > 0xffffff)
                throw new InvalidDataException("MID1 ID exceeds 24 bits.");
            return FormattableString.Invariant($"{id}, {subId}");
        }
    }

    public sealed class IsoBmgPlan
    {
        private readonly List<object> groups = new();
        private readonly HashSet<string> legacyTargets = new(StringComparer.OrdinalIgnoreCase);
        public int OperationCount { get; private set; }

        private static void ValidatePath(string path)
        {
            if (
                path == null
                || path.Length > 512
                || !Regex.IsMatch(path, @"\Ares/Msgus/[A-Za-z0-9_]+/[A-Za-z0-9_]+\.bmg\z")
            )
                throw new InvalidDataException("Invalid message path.");
        }

        private static string Index(string index)
        {
            if (!Regex.IsMatch(index ?? "", @"\A0x[0-9a-fA-F]{1,8}\z"))
                throw new InvalidDataException("Invalid message index.");
            return "0x"
                + Convert.ToUInt32(index[2..], 16).ToString("x", CultureInfo.InvariantCulture);
        }

        private static string MessageId(string value)
        {
            var parts = value.Split(',');
            if (
                parts.Length != 2
                || !uint.TryParse(
                    parts[0].Trim(),
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out uint id
                )
                || !byte.TryParse(
                    parts[1].Trim(),
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out byte sub
                )
            )
                throw new InvalidDataException("Invalid MID1 ID.");
            return IsoBmgOption.Id(id, sub);
        }

        private static bool AllTextLinesValid(JsonElement value)
        {
            foreach (var line in value.EnumerateArray())
            {
                if (
                    line.ValueKind != JsonValueKind.String
                    || line.GetString().Contains('\0')
                    || line.GetString().Contains('\x1a')
                )
                    return false;
            }
            return true;
        }

        private static void ValidateHexRows(JsonElement rows, int hexDigits, bool single)
        {
            if (
                rows.ValueKind != JsonValueKind.Array
                || rows.GetArrayLength() == 0
                || rows.GetArrayLength() > ushort.MaxValue
                || (single && rows.GetArrayLength() != 1)
            )
                throw new InvalidDataException("Invalid flow record count.");
            foreach (var row in rows.EnumerateArray())
            {
                if (
                    row.ValueKind != JsonValueKind.String
                    || !Regex.IsMatch(row.GetString(), @"\A[0-9a-fA-F]{" + hexDigits + @"}\z")
                )
                    throw new InvalidDataException("Invalid flow record width or hex.");
            }
        }

        private static object ResolveFlow(IsoBmgOption option)
        {
            if (option.MessageId != null || option.Data.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("Invalid flow selector.");
            var result = new Dictionary<string, object>
            {
                ["Operation"] = option.Operation,
                ["Section"] = option.Section,
            };
            bool modify = option.Operation == "modify";
            if (modify)
            {
                result.Add("Index", Index(option.Index));
            }
            else if (option.Operation != "add" || option.Index != null || option.Section != "FLW1")
                throw new InvalidDataException("Unsupported flow operation.");

            if (option.Data.EnumerateObject().Count() != 1)
                throw new InvalidDataException("Expected one flow data object.");
            if (option.Section == "FLW1")
            {
                if (
                    !option.Data.TryGetProperty("Data", out var data)
                    || data.ValueKind != JsonValueKind.Object
                )
                    throw new InvalidDataException("Missing FLW1 data.");
                var names = new HashSet<string>(StringComparer.Ordinal);
                foreach (var property in data.EnumerateObject())
                {
                    if (!names.Add(property.Name))
                        throw new InvalidDataException("Duplicate flow table.");
                    switch (property.Name)
                    {
                        case "flwTable":
                            ValidateHexRows(property.Value, 16, modify);
                            break;
                        case "flwIndexTable":
                            ValidateHexRows(property.Value, 4, modify);
                            break;
                        default:
                            throw new InvalidDataException("Unknown flow table.");
                    }
                }
                if (names.Count == 0)
                    throw new InvalidDataException("Empty FLW1 operation.");
            }
            else if (option.Section == "FLI1" && modify)
            {
                if (!option.Data.TryGetProperty("RawData", out var raw))
                    throw new InvalidDataException("Missing FLI1 record.");
                // The codec supports shorter terminal records too; use full
                // 8-byte records in the typed authoring API.
                ValidateHexRows(raw, 16, true);
            }
            else
                throw new InvalidDataException("Unsupported flow section.");
            result.Add("ChangeData", option.Data.Clone());
            return result;
        }

        private static object Resolve(IsoBmgOption option)
        {
            if (option != null && option.Section != null)
                return ResolveFlow(option);
            if (
                option == null
                || option.Data.ValueKind != JsonValueKind.Object
                || (option.Index == null) == (option.MessageId == null)
            )
                throw new InvalidDataException("Expected one BMG selector and a data object.");
            var result = new Dictionary<string, object> { ["Operation"] = option.Operation };
            if (option.Index != null)
                result.Add("Index", Index(option.Index));
            else
                result.Add("MessageId", MessageId(option.MessageId));
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in option.Data.EnumerateObject())
            {
                if (!names.Add(property.Name))
                    throw new InvalidDataException("Duplicate BMG field.");
                var v = property.Value;
                if (
                    option.Operation == "remove"
                    && property.Name == "allowIndexShift"
                    && v.ValueKind is JsonValueKind.True or JsonValueKind.False
                )
                    continue;
                if (option.Operation is not ("add" or "modify"))
                    throw new InvalidDataException("Invalid BMG operation.");
                if (
                    property.Name == "text"
                    && v.ValueKind == JsonValueKind.Array
                    && v.GetArrayLength() > 0
                    && AllTextLinesValid(v)
                )
                    continue;
                if (
                    property.Name == "attributes"
                    && v.ValueKind == JsonValueKind.String
                    && Regex.IsMatch(v.GetString(), @"\A(?:[0-9a-fA-F]{2})*\z")
                )
                    continue;
                throw new InvalidDataException("Invalid BMG field: " + property.Name);
            }
            if (
                option.Operation == "add"
                    && (
                        option.MessageId == null || !names.SetEquals(new[] { "text", "attributes" })
                    )
                || option.Operation == "modify" && names.Count == 0
                || option.Operation is not ("add" or "modify" or "remove")
            )
                throw new InvalidDataException("Invalid BMG operation data.");
            result.Add("ChangeData", option.Data.Clone());
            return result;
        }

        public void Add(string path, IsoBmgOption option)
        {
            AddGroup(path, option);
        }

        public void AddGroup(string path, params IsoBmgOption[] options)
        {
            ValidatePath(path);
            if (options == null || options.Length == 0)
                throw new InvalidDataException("Empty BMG group.");
            var resolved = options.Select(Resolve).ToArray();
            int count = checked(OperationCount + resolved.Length);
            groups.Add(new { FilePath = path, Changes = resolved });
            OperationCount = count;
        }

        public void AddLegacyText(string path, string index, string[] lines)
        {
            ValidatePath(path);
            if (lines == null)
                throw new InvalidDataException("Missing BMG text.");
            string key = path + "|" + Index(index);
            if (legacyTargets.Contains(key))
                throw new InvalidDataException("Duplicate message target.");
            Add(path, IsoBmgOption.ModifyAt(index, lines));
            legacyTargets.Add(key);
        }

        public void AddItem(
            string path,
            uint id,
            byte subId,
            int checkId,
            IReadOnlyDictionary<int, int> placements,
            Func<int, string[]> render
        )
        {
            if (
                placements == null
                || !placements.TryGetValue(checkId, out int item)
                || item < 0
                || item > 255
                || render == null
            )
                throw new InvalidDataException("Missing or invalid message item placement.");
            var lines = render(item);
            if (lines == null)
                throw new InvalidDataException("Missing BMG text.");
            Add(path, IsoBmgOption.ModifyId(id, subId, lines));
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
