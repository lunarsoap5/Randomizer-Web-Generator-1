using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using RarcTools.GCRebuilder;
using RarcTools.Patching;
using RarcTools.Storage;

namespace TPRandomizer.BrowserProduction;

// Resolved data is already computed by the generator. Never infer settings,
// consult check metadata, or fall back to test cosmetics in this layer.
internal static class ResolvedPlan
{
    const int MaxJson = 4 * 1024 * 1024; // 4MB

    static readonly JsonSerializerOptions Strict = new()
    {
        MaxDepth = 64,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    static string Bounded(string json)
    {
        if (string.IsNullOrEmpty(json) || Encoding.UTF8.GetByteCount(json) > MaxJson)
        {
            throw new InvalidDataException("Invalid patch section length");
        }
        return json;
    }

    static List<T> Dynamic<T>(string json)
        where T : class
    {
        return JsonSerializer.Deserialize<List<T>>(Bounded(json), Strict)
            ?? throw new InvalidDataException("Expected resolved array");
    }

    static bool Relative(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Length > 4096)
        {
            return false;
        }

        foreach (string part in path.Split('/'))
        {
            if (part.Length == 0 || part == "." || part == "..")
            {
                return false;
            }
            foreach (char character in part)
            {
                if (character == '\\' || character == ':' || char.IsControl(character))
                {
                    return false;
                }
            }
        }
        return true;
    }

    static bool Archive(string? path, string prefix)
    {
        return Relative(path)
            && path!.StartsWith(prefix, StringComparison.Ordinal)
            && path.EndsWith(".arc", StringComparison.OrdinalIgnoreCase);
    }

    internal static RandomizerPlan Create(
        string baselineDzx,
        string baselineBmg,
        string manifest,
        string cosmetics,
        string dzx,
        string bmg,
        Func<string, byte[]> load,
        GeneratorProfile profile
    )
    {
        var c = Dynamic<TextureRecolor>(cosmetics);
        var d = Dynamic<DZXPatch>(dzx);
        var m = Dynamic<BMGPatch>(bmg);
        foreach (var group in c)
        {
            if (
                group == null
                || !Archive(group.ArchiveDirectory, "res/")
                || group.TextureOptions is not { Count: > 0 }
                || group.TextureOptions.Any(o =>
                    o == null
                    || !Relative(o.FileName)
                    || !Enum.IsDefined(o.RecolorType)
                    || !Enum.IsDefined(o.Mode)
                    || o.Tolerance < 0
                    || o.Tolerance > 255
                )
            )
            {
                throw new InvalidDataException("Invalid resolved cosmetic group");
            }
        }
        foreach (var group in d)
        {
            if (
                group == null
                || !Relative(group.FilePath)
                || !Regex.IsMatch(
                    group.FilePath!,
                    @"\Ares/Stage/[A-Za-z0-9_]+/(?:R[0-9]+_00|STG_00)(?:\.arc)?\z"
                )
                || group.Changes is not { Count: > 0 }
                || group.Changes.Any(o =>
                    o == null
                    || string.IsNullOrEmpty(o.DataBlock)
                    || string.IsNullOrEmpty(o.Operation)
                )
            )
            {
                throw new InvalidDataException("Invalid resolved DZX group");
            }
        }
        foreach (var group in m)
        {
            if (
                group == null
                || !Relative(group.FilePath)
                || !group.FilePath!.StartsWith("res/Msgus/", StringComparison.Ordinal)
                || !group.FilePath.EndsWith(".bmg", StringComparison.OrdinalIgnoreCase)
                || group.Changes is not { Count: > 0 }
                || group.Changes.Any(o => o == null || string.IsNullOrEmpty(o.Operation))
            )
            {
                throw new InvalidDataException("Invalid resolved BMG group");
            }
        }
        var assets = RandomizerPlan.ParseJsonc<AssetPatch>(Bounded(manifest));
        var seedEntries = assets
            .SelectMany(g =>
                (g.Files ?? throw new InvalidDataException("Missing manifest Files")).Select(f =>
                    (Group: g, File: f)
                )
            )
            .Where(e =>
                string.Equals(e.File.FileName, "seed.bin", StringComparison.OrdinalIgnoreCase)
            )
            .ToArray();
        if (
            seedEntries.Length != 1
            || seedEntries[0].Group.Directory != "mod"
            || seedEntries[0].File.FileName != "seed.bin"
            || !string.IsNullOrEmpty(seedEntries[0].File.Subdirectory)
        )
        {
            throw new InvalidDataException("Expected one mod/seed.bin destination in manifest");
        }
        return new RandomizerPlan
        {
            StagePatches = RandomizerPlan
                .ParseJsonc<DZXPatch>(Bounded(baselineDzx))
                .Concat(d)
                .ToArray(),
            MessagePatches = RandomizerPlan
                .ParseJsonc<BMGPatch>(Bounded(baselineBmg))
                .Concat(m)
                .ToArray(),
            Manifest = assets,
            Cosmetics = c,
            LoadAsset = load,
            Profile = profile,
            Compression = new ArchiveCompressionPolicy(),
        };
    }

    internal static HashSet<RandomizerSteps> ExpectedStages(RandomizerPlan plan)
    {
        var stages = new HashSet<RandomizerSteps>
        {
            RandomizerSteps.Assets,
            RandomizerSteps.Copies,
            RandomizerSteps.Textures,
            RandomizerSteps.Portals,
            RandomizerSteps.Branding,
        };

        if (plan.StagePatches.Count > 0)
        {
            stages.Add(RandomizerSteps.Stages);
        }

        if (plan.MessagePatches.Count > 0)
        {
            stages.Add(RandomizerSteps.Messages);
        }

        if (plan.Cosmetics.Count > 0)
        {
            stages.Add(RandomizerSteps.Cosmetics);
        }
        return stages;
    }
}
