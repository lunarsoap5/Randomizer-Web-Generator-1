using System.Diagnostics;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using System.Text.Json;
using RarcTools.Browser;
using RarcTools.GCRebuilder;
using RarcTools.Patching;
using RarcTools.Storage;

namespace TPRandomizer.BrowserProduction;

[SupportedOSPlatform("browser")]
public static partial class BrowserHost
{
    const int MaxAsset = 64 * 1024 * 1024; // 64 MB

    [JSImport("assetSize", "tp-generation")]
    private static partial int AssetSize(string name);

    [JSImport("readAsset", "tp-generation")]
    private static partial int ReadAsset(
        string name,
        int offset,
        [JSMarshalAs<JSType.MemoryView>] Span<byte> bytes
    );

    [JSImport("progress", "tp-generation")]
    private static partial void Progress(string phase, string target, int done, int total);

    static string Name(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || name is "." or "..")
        {
            throw new InvalidDataException("Expected a flat asset name: " + name);
        }

        foreach (char character in name)
        {
            if (character is '/' or '\\' or ':' || char.IsControl(character))
            {
                throw new InvalidDataException("Expected a flat asset name: " + name);
            }
        }
        return name;
    }

    static List<AssetPatch> Manifest(string json)
    {
        return RandomizerPlan.ParseJsonc<AssetPatch>(json);
    }

    static string[] Names(List<AssetPatch> manifest)
    {
        var names = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var group in manifest)
        {
            foreach (
                var file in group.Files ?? throw new InvalidDataException("Missing manifest Files")
            )
            {
                string name = Name(file.FileName);
                if (seen.Add(name))
                {
                    names.Add(name);
                }
            }
        }
        foreach (string name in new[] { "TwilightPrincess.bti", "al_SWA.bti", "game_banner.bmp" })
        {
            if (seen.Add(name))
            {
                names.Add(name);
            }
        }
        return names.ToArray();
    }

    [JSExport]
    public static string RequiredAssets(string manifest)
    {
        return JsonSerializer.Serialize(Names(Manifest(manifest)));
    }

    [JSExport]
    public static string RuntimeInfo()
    {
        return OperatingSystem.IsBrowser() && Environment.Version.Major == 10
            ? $".NET {Environment.Version}; {System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture}"
            : throw new InvalidOperationException("Expected .NET 10 browser WASM");
    }

    static byte[] Load(string name)
    {
        Name(name);
        int size = AssetSize(name);
        if (size < 0 || size > MaxAsset)
        {
            throw new InvalidDataException("Missing or oversized asset: " + name);
        }
        var bytes = new byte[size];
        for (int pos = 0; pos < size; )
        {
            int n = Math.Min(OpfsStream.TransferSize, size - pos);
            int got = ReadAsset(name, pos, bytes.AsSpan(pos, n));
            if (got != n)
            {
                throw new IOException("Short asset read: " + name);
            }
            pos += got;
        }

        return bytes;
    }

    // JSExport entry point used by the production resolved ISO worker.
    [JSExport]
    public static string RunResolved(
        int sourceId,
        int scratchId,
        int outputId,
        string baselineDzx,
        string baselineBmg,
        string manifest,
        string cosmetics,
        string dzx,
        string bmg,
        double capacity
    )
    {
        if (capacity != GameCubeIso.FullDiscSize)
        {
            throw new ArgumentException("Invalid capacity");
        }
        return RunResolvedCore(
            sourceId,
            scratchId,
            outputId,
            baselineDzx,
            baselineBmg,
            manifest,
            cosmetics,
            dzx,
            bmg,
            (long)capacity
        );
    }

    private static string RunResolvedCore(
        int sourceId,
        int scratchId,
        int outputId,
        string baselineDzx,
        string baselineBmg,
        string manifest,
        string cosmetics,
        string dzx,
        string bmg,
        long capacity
    )
    {
        var profile = new GeneratorProfile();
        var plan = ResolvedPlan.Create(
            baselineDzx,
            baselineBmg,
            manifest,
            cosmetics,
            dzx,
            bmg,
            Load,
            profile
        );
        foreach (var name in Names(plan.Manifest.ToList()))
        {
            int n = AssetSize(name);
            if (n < 0 || n > MaxAsset || (name == "seed.bin" && n == 0))
            {
                throw new InvalidDataException("Missing/oversized asset: " + name);
            }
        }
        int completed = 0,
            rebuildDone = 0;
        var stages = new HashSet<RandomizerSteps>();
        var expected = ResolvedPlan.ExpectedStages(plan);
        var timer = Stopwatch.StartNew();
        void ReportPatch(RandomizerProgress e)
        {
            if (e.Completed)
            {
                completed += e.Operations;
                stages.Add(e.Step);
            }
            Progress(e.Step.ToString(), e.Target, completed, 0);
        }

        void ReportRebuild(int i, int n, string path)
        {
            rebuildDone = i;
            if (i == 1 || i == n || i % 100 == 0)
            {
                Progress("Rebuild", path, i, n);
            }
        }

        var result = BrowserGeneration.Run(
            sourceId,
            scratchId,
            outputId,
            plan,
            capacity,
            true,
            ReportPatch,
            ReportRebuild
        );
        if (
            result.Patch is null
            || completed != result.Patch.Operations
            || rebuildDone != result.Rebuild.FileCount
            || !stages.SetEquals(expected)
        )
        {
            throw new InvalidDataException("Incomplete resolved generation progress");
        }

        using var report = new StringWriter();
        profile.Print(report);
        return JsonSerializer.Serialize(
            new
            {
                gameId = result.Patch.GameId,
                operations = completed,
                stages = stages.Count,
                stageNames = stages.Select(s => s.ToString()).Order().ToArray(),
                bytes = result.Rebuild.Capacity,
                files = result.Rebuild.FileCount,
                directories = result.Rebuild.DirectoryCount,
                scratchBytes = result.Rebuild.ScratchBytes,
                tailPadding = result.Rebuild.TailPadding,
                audited = true,
                managedMs = timer.Elapsed.TotalMilliseconds,
                encodeCalls = profile.Timings.Count(t => t.Category == "Yaz0 encode"),
                profile = report.ToString(),
            }
        );
    }
}
