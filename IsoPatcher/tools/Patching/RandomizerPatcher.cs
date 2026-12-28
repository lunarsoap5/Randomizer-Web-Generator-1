using System.Diagnostics;
using System.Text.Json;
using RarcTools.GCRebuilder;

namespace RarcTools.Patching;

[Flags]
public enum RandomizerSteps
{
    None = 0,
    Stages = 1,
    Messages = 2,
    Assets = 4,
    Copies = 8,
    Textures = 16,
    Cosmetics = 32,
    Portals = 64,
    Branding = 128,
    All = Stages | Messages | Assets | Copies | Textures | Cosmetics | Portals | Branding,
}

/// <summary>Platform-neutral inputs. Selected stages run in legacy order. Lists may be empty
/// intentionally; the desktop entry point loads the existing JSONC files.</summary>
public sealed class RandomizerPlan
{
    public RandomizerSteps Steps { get; init; } = RandomizerSteps.All;
    public IReadOnlyList<DZXPatch> StagePatches { get; init; } = Array.Empty<DZXPatch>();
    public IReadOnlyList<BMGPatch> MessagePatches { get; init; } = Array.Empty<BMGPatch>();
    public IReadOnlyList<AssetPatch> Manifest { get; init; } = Array.Empty<AssetPatch>();
    public IReadOnlyList<TextureRecolor> Cosmetics { get; init; } = Array.Empty<TextureRecolor>();
    public Func<string, byte[]>? LoadAsset { get; init; }
    public int BannerLanguageIndex { get; init; }
    public ArchiveCompressionPolicy Compression { get; init; } = new();
    public GeneratorProfile? Profile { get; init; }

    public static List<T> ParseJsonc<T>(string json)
    {
        return JsonSerializer.Deserialize<List<T>>(
            json,
            new JsonSerializerOptions
            {
                ReadCommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
            }
        ) ?? throw new InvalidDataException("Expected a JSONC array.");
    }
}

public sealed record RandomizerProgress(
    RandomizerSteps Step,
    string Target,
    bool Completed,
    int Operations,
    bool? Changed,
    long? OldOffset,
    long? NewOffset,
    int? OldLength,
    int? NewLength,
    long FreeBytes,
    long LargestFreeRange,
    long FstLength,
    long FstCapacity,
    TimeSpan Elapsed
)
{
    public bool HasPhysicalOffsets { get; init; } = true;
    public bool Relocated
    {
        get
        {
            return HasPhysicalOffsets
                && OldOffset.HasValue
                && NewOffset.HasValue
                && OldOffset != NewOffset;
        }
    }
}

public sealed record RandomizerReport(
    string OriginalGameId,
    string GameId,
    long InitialFreeBytes,
    long FinalFreeBytes,
    long MinimumObservedFreeBytes,
    long LargestFreeRange,
    int FreeRangeCount,
    long OriginalFstOffset,
    long FstOffset,
    long OriginalFstLength,
    long FstLength,
    long OriginalFstCapacity,
    long FstCapacity,
    TimeSpan Elapsed,
    IReadOnlyList<RandomizerProgress> Commits
)
{
    public bool HasPhysicalOffsets { get; init; } = true;
    public int Operations
    {
        get
        {
            int total = 0;
            foreach (var commit in Commits)
                total = checked(total + commit.Operations);
            return total;
        }
    }
    public int ChangedCommits
    {
        get
        {
            int count = 0;
            foreach (var commit in Commits)
            {
                if (commit.Changed == true)
                    count = checked(count + 1);
            }
            return count;
        }
    }
    public int RelocatedCommits
    {
        get
        {
            int count = 0;
            foreach (var commit in Commits)
            {
                if (commit.Relocated)
                    count = checked(count + 1);
            }
            return count;
        }
    }
    public long NetFreeBytesConsumed
    {
        get { return InitialFreeBytes - FinalFreeBytes; }
    }
    public IReadOnlyList<string> TargetPaths
    {
        get
        {
            var targets = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var commit in Commits)
            {
                if (commit.NewOffset.HasValue && seen.Add(commit.Target))
                    targets.Add(commit.Target);
            }
            return targets.ToArray();
        }
    }
}

/// <summary>Applies resource patches to a caller-owned working image. No file paths, extraction,
/// disk copy, implicit free-space discovery or external executable patching. Not transactional;
/// on failure discard the working image. Run only once on the appropriate base.</summary>
public sealed class RandomizerPatcher
{
    private readonly IIsoFileSystem iso;
    private bool used;

    public RandomizerPatcher(IIsoFileSystem iso)
    {
        this.iso = iso ?? throw new ArgumentNullException(nameof(iso));
    }

    public RandomizerReport Run(RandomizerPlan plan, Action<RandomizerProgress>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (used)
            throw new InvalidOperationException(
                "Create a new patcher for a new working image; a run is not idempotent."
            );
        if (plan.Steps == RandomizerSteps.None || (plan.Steps & ~RandomizerSteps.All) != 0)
            throw new ArgumentException("Invalid patch steps.");
        if (!iso.GameId.StartsWith("GZ2", StringComparison.Ordinal))
            throw new InvalidDataException("Expected a Twilight Princess GameCube image.");
        used = true;
        var watch = Stopwatch.StartNew();
        var commits = new List<RandomizerProgress>();
        string originalId = iso.GameId;
        long initialFst = iso.FstLength,
            initialCapacity = iso.FstCapacity,
            initialFstOffset = iso.FstOffset;
        long Free()
        {
            return iso.GetVerifiedFreeSpace().Sum(x => x.Length);
        }
        long Largest()
        {
            return iso.GetVerifiedFreeSpace().Select(x => x.Length).DefaultIfEmpty(0).Max();
        }
        long initialFree = Free(),
            minimumFree = initialFree;
        using var patchTiming = plan.Profile?.Time("Resource patching");
        var patcher = new IsoPatcher(iso, policy: plan.Compression, profile: plan.Profile);
        var stages = new StagePatcher(patcher);
        var messages = new MessagePatcher(patcher);
        var assets = new AssetPatcher(iso, policy: plan.Compression, profile: plan.Profile);
        var models = new ModelPatcher(patcher);
        var map = new FieldMapPatcher(patcher);
        bool Has(RandomizerSteps s)
        {
            return (plan.Steps & s) != 0;
        }
        byte[] Load(string name)
        {
            byte[] data = plan.LoadAsset?.Invoke(name)
                ?? throw new InvalidDataException("Missing asset provider or asset: " + name);
            if (data.Length > 64 * 1024 * 1024)
                throw new InvalidDataException("Asset exceeds 64 MiB: " + name);
            return data;
        }
        RandomizerProgress Event(
            RandomizerSteps step,
            string target,
            bool done,
            int count,
            bool? changed = null,
            GameCubeIso.IsoFile? before = null,
            GameCubeIso.IsoFile? after = null
        )
        {
            return new(
                step,
                target,
                done,
                count,
                changed,
                before?.Offset,
                after?.Offset,
                before?.Length,
                after?.Length,
                Free(),
                Largest(),
                iso.FstLength,
                iso.FstCapacity,
                watch.Elapsed
            )
            {
                HasPhysicalOffsets = iso.HasPhysicalOffsets,
            };
        }
        var starts = new Dictionary<(RandomizerSteps, string), TimeSpan>();
        void Publish(RandomizerProgress e)
        {
            if (plan.Profile != null)
            {
                var key = (e.Step, e.Target);
                if (!e.Completed)
                    starts[key] = e.Elapsed;
                else if (starts.Remove(key, out var start))
                    plan.Profile.Record("Stage / " + e.Step, e.Target, e.Elapsed - start);
            }
            minimumFree = Math.Min(minimumFree, e.FreeBytes);
            if (e.Completed)
                commits.Add(e);
            progress?.Invoke(e);
        }
        void Guard(RandomizerSteps step, string target, Action action)
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                string storage = iso.HasPhysicalOffsets
                    ? $"{Free():N0} verified free bytes, largest range {Largest():N0}"
                    : "staged overlay";
                throw new InvalidOperationException(
                    $"{step}: {target}; {storage}. Discard the working image. {e.Message}",
                    e
                );
            }
        }
        void FileUnit(RandomizerSteps step, string target, int count, Func<bool> edit)
        {
            void ApplyFileEdit()
            {
                var before = iso.FileExists(target) ? iso.GetFile(target) : null;
                Publish(Event(step, target, false, count, before: before));
                bool changed = edit();
                var after = iso.GetFile(target);
                Publish(Event(step, target, true, count, changed, before, after));
            }
            Guard(step, target, ApplyFileEdit);
        }
        // Exact FST spelling is preferred; legacy Windows JSONC sometimes differs in case.
        // A unique case-insensitive archive match is safe; ambiguous matches are never guessed.
        string Existing(string path)
        {
            if (iso.FileExists(path))
                return iso.GetFile(path).Path;
            var found = iso.GetFiles()
                .Where(f => string.Equals(f.Path, path, StringComparison.OrdinalIgnoreCase))
                .ToArray();
            return found.Length == 1
                ? found[0].Path
                : throw new InvalidDataException(
                    $"Expected one ISO file for '{path}', found {found.Length}."
                );
        }
        string StagePath(DZXPatch p)
        {
            string path = (
                p.FilePath ?? throw new InvalidDataException("Missing DZX path.")
            ).Replace('\\', '/');
            return Existing(
                path.EndsWith(".arc", StringComparison.OrdinalIgnoreCase) ? path : path + ".arc"
            );
        }
        (string Archive, string Member) MessagePath(BMGPatch p)
        {
            string path = (
                p.FilePath ?? throw new InvalidDataException("Missing BMG path.")
            ).Replace('\\', '/');
            int split = path.LastIndexOf('/');
            if (split <= 0 || !path.EndsWith(".bmg", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Invalid BMG path: " + path);
            return (Existing(path[..split] + ".arc"), path[(split + 1)..]);
        }
        // Validate fixed external assets before any mutation. Manifest payloads are loaded by group.
        byte[]? title = null,
            sword = null,
            bmp = null;
        if (Has(RandomizerSteps.Textures))
        {
            title = Load("TwilightPrincess.bti");
            sword = Load("al_SWA.bti");
            _ = BmdTexture.LoadFromBti(title);
            _ = BmdTexture.LoadFromBti(sword);
        }
        if (Has(RandomizerSteps.Branding))
        {
            bmp = Load("game_banner.bmp");
            var b = new BannerPatcher(patcher, iso.GameId[3] == 'J').Read();
            b.ImportBmp(bmp);
            _ = b.GetMetadata(plan.BannerLanguageIndex);
        }
        if (Has(RandomizerSteps.Stages))
        {
            var resolved = plan
                .StagePatches.Select(p =>
                    (
                        Path: StagePath(p),
                        Changes: p.Changes ?? throw new InvalidDataException("Missing DZX changes.")
                    )
                )
                .ToArray();
            for (int i = 0; i < resolved.Length; )
            {
                string path = resolved[i].Path;
                int end = i + 1;
                while (end < resolved.Length && resolved[end].Path == path)
                    end++;
                var changes = resolved[i..end].SelectMany(x => x.Changes).ToArray();
                bool stage = path.Contains("STG_00", StringComparison.OrdinalIgnoreCase);
                FileUnit(RandomizerSteps.Stages, path, changes.Length, () =>
                    stages
                        .Modify(
                            path,
                            stage ? StagePatcher.StageMember : StagePatcher.RoomMember,
                            d =>
                                StagePatcher.ApplyChanges(
                                    d,
                                    changes,
                                    path.Contains("R_SP109/R03", StringComparison.OrdinalIgnoreCase)
                                )
                        )
                        .Changed
                );
                i = end;
            }
        }
        if (Has(RandomizerSteps.Messages))
        {
            var resolved = plan
                .MessagePatches.Select(p =>
                    (
                        Path: MessagePath(p),
                        Changes: p.Changes ?? throw new InvalidDataException("Missing BMG changes.")
                    )
                )
                .ToArray();
            for (int i = 0; i < resolved.Length; )
            {
                var path = resolved[i].Path;
                int end = i + 1;
                while (end < resolved.Length && resolved[end].Path == path)
                    end++;
                var changes = resolved[i..end].SelectMany(x => x.Changes).ToArray();
                FileUnit(RandomizerSteps.Messages, path.Archive, changes.Length, () =>
                    messages
                        .Modify(path.Archive, path.Member, d =>
                            MessagePatcher.ApplyChanges(d, changes)
                        )
                        .Changed
                );
                i = end;
            }
        }
        if (Has(RandomizerSteps.Assets))
        {
            Guard(RandomizerSteps.Assets, "manifest", () =>
                assets.ApplyManifest(
                    plan.Manifest,
                    Load,
                    onCommit: (r, count, before) =>
                        Publish(
                            Event(
                                RandomizerSteps.Assets,
                                r.Path,
                                true,
                                count,
                                r.Changed,
                                before,
                                iso.GetFile(r.Path)
                            )
                        ),
                    onStart: (path, count) =>
                        Publish(
                            Event(
                                RandomizerSteps.Assets,
                                path,
                                false,
                                count,
                                before: iso.FileExists(path) ? iso.GetFile(path) : null
                            )
                        )
                )
            );
        }
        if (Has(RandomizerSteps.Copies))
        {
            FileUnit(RandomizerSteps.Copies, "res/Object/O_gD_mem3.arc", 1, () =>
                assets
                    .CopyFile("res/Object/O_gD_mem2.arc", "res/Object/O_gD_mem3.arc", true)
                    .Changed
            );
            FileUnit(RandomizerSteps.Copies, "res/Object/O_gD_CROD1.arc", 1, () =>
                assets
                    .CopyFile("res/Object/O_gD_CROD.arc", "res/Object/O_gD_CROD1.arc", true)
                    .Changed
            );
        }
        if (Has(RandomizerSteps.Textures))
        {
            FileUnit(RandomizerSteps.Textures, "res/Object/Title.arc", 1, () =>
                models
                    .ReplaceTexture("res/Object/Title.arc", "bmdr/titlelogo_r.bmd", 5, title!)
                    .Changed
            );
            FileUnit(RandomizerSteps.Textures, "res/Object/Alink.arc", 1, () =>
                models.ReplaceTexture("res/Object/Alink.arc", "bmwr/al_swa.bmd", 1, sword!).Changed
            );
        }
        if (Has(RandomizerSteps.Cosmetics))
        {
            var groups = plan
                .Cosmetics.Select(g =>
                    (Path: Existing(ModelPatcher.ResolveArchivePath(g.ArchiveDirectory!)), Group: g)
                )
                .ToArray();
            for (int i = 0; i < groups.Length; )
            {
                string path = groups[i].Path;
                int end = i + 1;
                while (end < groups.Length && groups[end].Path == path)
                    end++;
                var batch = groups[i..end];
                int count = batch.Sum(x =>
                    (
                        x.Group.TextureOptions
                        ?? throw new InvalidDataException("Missing cosmetic options.")
                    ).Count
                );
                FileUnit(RandomizerSteps.Cosmetics, path, count, () =>
                    patcher
                        .ModifyArchive(path, a =>
                        {
                            foreach (var x in batch)
                                ModelPatcher.ApplyCosmetics(a, x.Group);
                        })
                        .Changed
                );
                i = end;
            }
        }
        if (Has(RandomizerSteps.Portals))
            FileUnit(RandomizerSteps.Portals, FieldMapPatcher.ArchivePath, 1, () =>
                map.ApplyRandomizerPortals().Changed
            );
        if (Has(RandomizerSteps.Branding))
        {
            FileUnit(RandomizerSteps.Branding, "opening.bnr", 1, () =>
                new BannerPatcher(patcher, iso.GameId[3] == 'J')
                    .ApplyRandomizerBranding(bmp!, plan.BannerLanguageIndex)
                    .Changed
            );
            void ChangeGameId()
            {
                Publish(Event(RandomizerSteps.Branding, "Game ID", false, 1));
                string old = iso.GameId;
                iso.SetMakerCode("99");
                Publish(Event(RandomizerSteps.Branding, "Game ID", true, 1, old != iso.GameId));
            }
            Guard(RandomizerSteps.Branding, "Game ID", ChangeGameId);
        }
        iso.Flush();
        watch.Stop();
        return new RandomizerReport(
            originalId,
            iso.GameId,
            initialFree,
            Free(),
            Math.Min(minimumFree, Free()),
            Largest(),
            iso.GetVerifiedFreeSpace().Count,
            initialFstOffset,
            iso.FstOffset,
            initialFst,
            iso.FstLength,
            initialCapacity,
            iso.FstCapacity,
            watch.Elapsed,
            commits.AsReadOnly()
        )
        {
            HasPhysicalOffsets = iso.HasPhysicalOffsets,
        };
    }
}
