using System.Globalization;
using System.Security.Cryptography;
using RarcTools.GCRebuilder;

namespace RarcTools.Patching;

/// <summary>Desktop-only file adapter. The core RandomizerPatcher needs neither paths nor FileStream.</summary>
public static class DirectIsoGenerator
{
    private sealed record Pool(long Offset, long Length)
    {
        public long End
        {
            get { return checked(Offset + Length); }
        }
    }

    private const string Usage =
        "Usage: <source.iso> <output.iso> [--pool <hex-offset> <hex-length>]... [--assets <directory>] [--patches <directory>] [--cosmetics <jsonc-file>] [--steps Stages,Messages,Assets,Copies,Textures,Cosmetics,Portals,Branding] [--confirm-fresh-resources] [--audit] [--compression preserve|none|required-only] [--compression-rules <jsonc-file>] [--profile] [--rebuild [--rebuild-size <hex-bytes>]] [--rebuild-only]";

    public static int RunCli(string[] args, bool auditByDefault = false)
    {
        if (args.Length == 0 || (args.Length == 1 && args[0] is "--help" or "-h"))
        {
            Console.WriteLine(Usage);
            Console.WriteLine(
                "Default compression: none (edited outer RARC only). Required-only requires a rules file."
            );
            return 0;
        }
        string? partial = null;
        bool created = false;
        GeneratorProfile? profile = null;
        try
        {
            if (args.Length < 2)
                throw new ArgumentException(Usage);
            string sourcePath = Path.GetFullPath(args[0]),
                outputPath = Path.GetFullPath(args[1]);
            if (
                string.Equals(
                    sourcePath,
                    outputPath,
                    OperatingSystem.IsWindows()
                        ? StringComparison.OrdinalIgnoreCase
                        : StringComparison.Ordinal
                )
            )
                throw new ArgumentException("Source and output must differ.");
            if (File.Exists(outputPath) || Directory.Exists(outputPath))
                throw new IOException("Output already exists: " + outputPath);
            partial = outputPath + ".partial";
            if (File.Exists(partial) || Directory.Exists(partial))
                throw new IOException("Partial output already exists: " + partial);
            string assetsDir = "mod_assets",
                patchDir = Directory.Exists("Generator/patch_files")
                    ? "Generator/patch_files"
                    : "patch_files";
            string? cosmeticsPath = null,
                rulesPath = null;
            var compression = ArchiveCompressionMode.None;
            bool audit = auditByDefault,
                confirmFresh = false,
                rebuild = false,
                rebuildOnly = false,
                stepsSpecified = false;
            long? rebuildSize = null;
            var steps = RandomizerSteps.All;
            var pools = new List<Pool>();
            int i = 2;
            string Next(string option)
            {
                return i < args.Length
                    ? args[i++]
                    : throw new ArgumentException("Missing argument for " + option);
            }
            while (i < args.Length)
            {
                string option = args[i++];
                switch (option)
                {
                    case "--rebuild":
                        rebuild = true;
                        break;
                    case "--rebuild-only":
                        rebuild = true;
                        rebuildOnly = true;
                        break;
                    case "--rebuild-size":
                        rebuildSize = Hex(Next(option));
                        break;
                    case "--pool":
                        pools.Add(new(Hex(Next(option)), Hex(Next(option))));
                        break;
                    case "--assets":
                        assetsDir = Next(option);
                        break;
                    case "--patches":
                        patchDir = Next(option);
                        break;
                    case "--cosmetics":
                        cosmeticsPath = Next(option);
                        break;
                    case "--steps":
                        stepsSpecified = true;
                        steps = RandomizerSteps.None;
                        foreach (
                            string name in Next(option).Split(',', StringSplitOptions.TrimEntries)
                        )
                        {
                            if (
                                !Enum.GetNames<RandomizerSteps>()
                                    .Contains(name, StringComparer.OrdinalIgnoreCase)
                                || !Enum.TryParse<RandomizerSteps>(name, true, out var step)
                                || step == RandomizerSteps.None
                            )
                                throw new ArgumentException("Invalid step: " + name);
                            steps |= step;
                        }
                        break;
                    case "--confirm-fresh-resources":
                        confirmFresh = true;
                        break;
                    case "--audit":
                        audit = true;
                        break;
                    case "--profile":
                        profile ??= new GeneratorProfile();
                        break;
                    case "--compression-rules":
                        rulesPath = Next(option);
                        break;
                    case "--compression":
                        switch (Next(option).ToLowerInvariant())
                        {
                            case "preserve":
                                compression = ArchiveCompressionMode.Preserve;
                                break;
                            case "none":
                                compression = ArchiveCompressionMode.None;
                                break;
                            case "required-only":
                                compression = ArchiveCompressionMode.RequiredOnly;
                                break;
                            default:
                                throw new ArgumentException("Invalid compression policy.");
                        }
                        break;
                    default:
                        throw new ArgumentException("Unknown option: " + option + "\n" + Usage);
                }
            }
            if (rebuild && pools.Count != 0)
                throw new ArgumentException(
                    "--rebuild does not use --pool; choose one storage mode."
                );
            if (!rebuild && rebuildSize.HasValue)
                throw new ArgumentException("--rebuild-size requires --rebuild or --rebuild-only.");
            if (
                rebuildSize.HasValue
                && (rebuildSize.Value < 0x2440 || rebuildSize.Value > GameCubeIso.FullDiscSize)
            )
                throw new ArgumentException("Invalid rebuild capacity.");
            if (rebuildOnly && stepsSpecified)
                throw new ArgumentException("--rebuild-only cannot be combined with --steps.");
            if (rebuildOnly)
                steps = RandomizerSteps.None;
            else if (steps == RandomizerSteps.None)
                throw new ArgumentException("No steps selected.");
            bool Has(RandomizerSteps s)
            {
                return (steps & s) != 0;
            }
            if (cosmeticsPath != null && !Has(RandomizerSteps.Cosmetics))
                throw new ArgumentException("--cosmetics requires the Cosmetics step.");
            assetsDir = Path.GetFullPath(assetsDir);
            patchDir = Path.GetFullPath(patchDir);
            string AssetPath(string name)
            {
                if (
                    string.IsNullOrWhiteSpace(name)
                    || name is "." or ".."
                    || name.Any(c => c is '/' or '\\' or ':' || char.IsControl(c))
                )
                    throw new InvalidDataException("Expected a flat asset name: " + name);
                return Path.Combine(assetsDir, name);
            }
            byte[] ReadAsset(string name)
            {
                string path = AssetPath(name);
                using var f = File.OpenRead(path);
                if (f.Length > 64 * 1024 * 1024)
                    throw new InvalidDataException("Asset exceeds 64 MiB: " + name);
                byte[] b = new byte[checked((int)f.Length)];
                f.ReadExactly(b);
                return b;
            }
            T[] Load<T>(string file)
            {
                return RandomizerPlan.ParseJsonc<T>(File.ReadAllText(file)).ToArray();
            }
            var policy =
                rulesPath == null
                    ? new ArchiveCompressionPolicy(compression)
                    : ArchiveCompressionPolicy.Parse(compression, File.ReadAllText(rulesPath));
            Console.WriteLine(
                $"Compression policy: {policy.Mode}; {policy.RulePaths.Count} exact-path exceptions (edited outer RARC only)."
            );
            var plan = new RandomizerPlan
            {
                Compression = policy,
                Profile = profile,
                Steps = steps,
                LoadAsset = ReadAsset,
                StagePatches = Has(RandomizerSteps.Stages)
                    ? Load<DZXPatch>(Path.Combine(patchDir, "dzx_patches.jsonc"))
                    : Array.Empty<DZXPatch>(),
                MessagePatches = Has(RandomizerSteps.Messages)
                    ? Load<BMGPatch>(Path.Combine(patchDir, "bmg_patches.jsonc"))
                    : Array.Empty<BMGPatch>(),
                Manifest = Has(RandomizerSteps.Assets)
                    ? Load<AssetPatch>(AssetPath("manifest.jsonc"))
                    : Array.Empty<AssetPatch>(),
                Cosmetics = Array.Empty<TextureRecolor>(),
            };
            // Check all named asset files before making a 1.4 GiB working copy.
            void CheckAsset(string name)
            {
                var f = new FileInfo(AssetPath(name));
                if (!f.Exists)
                    throw new FileNotFoundException("Missing asset: " + f.FullName);
                if (f.Length > 64 * 1024 * 1024)
                    throw new InvalidDataException("Asset exceeds 64 MiB: " + name);
            }
            foreach (var group in plan.Manifest)
            foreach (
                var file in group.Files ?? throw new InvalidDataException("Missing manifest Files.")
            )
                CheckAsset(file.FileName ?? throw new InvalidDataException("Missing asset name."));
            if (Has(RandomizerSteps.Textures))
            {
                CheckAsset("TwilightPrincess.bti");
                CheckAsset("al_SWA.bti");
            }
            if (Has(RandomizerSteps.Branding))
                CheckAsset("game_banner.bmp");
            using var source = File.OpenRead(sourcePath);
            using var src = new GameCubeIso(source, true);
            if (!src.GameId.StartsWith("GZ2", StringComparison.Ordinal))
                throw new InvalidDataException("Not a Twilight Princess GameCube image.");
            if (
                src.GameId.EndsWith("99", StringComparison.Ordinal)
                && (steps & (RandomizerSteps.Stages | RandomizerSteps.Messages)) != 0
                && !confirmFresh
            )
                throw new InvalidOperationException(
                    "The image has maker code 99. DZX/BMG additions and removals are not idempotent. Use a fresh resource base, or select only other steps. --confirm-fresh-resources is only for a base known not to contain those resource patches."
                );
            if (rebuild)
            {
                Console.WriteLine(
                    $"Source {src.GameId}; {source.Length:N0} bytes; steps: {steps}; copy-on-write rebuild (no verified pool needed)."
                );
                Console.WriteLine(
                    "Rebuild moves indexed files and discards unindexed bytes outside the preserved boot prefix. Use only on a compatible base; raw disc references cannot be detected automatically."
                );
                byte[]? originalHash = null;
                if (audit)
                    using (profile?.Time("Source hash (before)"))
                        originalHash = Hash(source);
                RandomizerReport? stagedReport = null;
                IsoOverlay.RebuildResult result;
                string scratchPath = partial + ".overlay-" + Guid.NewGuid().ToString("N");
                using (
                    var scratch = new FileStream(
                        scratchPath,
                        FileMode.CreateNew,
                        FileAccess.ReadWrite,
                        FileShare.None,
                        128 * 1024,
                        FileOptions.DeleteOnClose
                    )
                )
                using (var overlay = new IsoOverlay(source, scratch, leaveOpen: true))
                using (
                    var output = new FileStream(
                        partial,
                        FileMode.CreateNew,
                        FileAccess.ReadWrite,
                        FileShare.None
                    )
                )
                {
                    created = true;
                    if (!rebuildOnly)
                        stagedReport = new RandomizerPatcher(overlay).Run(plan, PrintProgress);
                    Console.WriteLine(
                        $"Overlay: {overlay.StagedFiles:N0} staged files, {overlay.StagedBytes:N0} live bytes, {overlay.ScratchBytes:N0} scratch bytes. Planning final layout..."
                    );
                    result = overlay.Rebuild(
                        output,
                        rebuildSize ?? GameCubeIso.FullDiscSize,
                        audit,
                        (n, total, path) =>
                        {
                            if (n == 1 || n % 250 == 0 || n == total)
                                Console.WriteLine($"Rebuild {n:N0}/{total:N0}: {path}");
                        },
                        profile == null
                            ? null
                            : (name, elapsed) => profile.Record(name, "", elapsed)
                    );
                    using (profile?.Time("Reopened output / semantic audit"))
                    using (var reopened = new GameCubeIso(output, true))
                    {
                        if (audit)
                        {
                            // Verify semantic outputs in addition to the overlay's full file/prefix comparison.
                            if (Has(RandomizerSteps.Portals))
                                Require(
                                    new FieldMapPatcher(new IsoPatcher(reopened))
                                        .ReadPortalData()
                                        .SequenceEqual(FieldMapTools.GeneratePortalDataBytes()),
                                    "final portal table"
                                );
                            if (Has(RandomizerSteps.Branding))
                            {
                                Require(
                                    reopened.GameId == src.GameId[..4] + "99",
                                    "expected branded game ID"
                                );
                                var banner = new BannerPatcher(
                                    new IsoPatcher(reopened),
                                    reopened.GameId[3] == 'J'
                                ).Read();
                                var m = banner.GetMetadata(plan.BannerLanguageIndex);
                                Require(
                                    m.ShortName == "TP Randomizer"
                                        && m.LongName == "Twilight Princess Randomizer"
                                        && m.ShortMaker == "ZSRTP"
                                        && m.LongMaker == "ZSRTP",
                                    "banner metadata"
                                );
                                byte[] before = banner.ToArray();
                                banner.ImportBmp(ReadAsset("game_banner.bmp"));
                                Require(before.SequenceEqual(banner.ToArray()), "banner image");
                            }
                            if (stagedReport != null)
                            {
                                var targets = stagedReport.TargetPaths.ToHashSet(
                                    StringComparer.Ordinal
                                );
                                foreach (var f in src.GetFiles())
                                    if (!targets.Contains(f.Path))
                                        Require(
                                            overlay.IsUnchangedSourceFile(f.Path),
                                            "unrelated source file: " + f.Path
                                        );
                                foreach (var f in reopened.GetFiles())
                                    if (!src.FileExists(f.Path))
                                        Require(
                                            targets.Contains(f.Path),
                                            "unexpected added file: " + f.Path
                                        );
                                foreach (string d in src.GetDirectories())
                                    Require(
                                        reopened.DirectoryExists(d),
                                        "original directory removed: " + d
                                    );
                                foreach (string d in reopened.GetDirectories())
                                    if (!src.DirectoryExists(d))
                                        Require(
                                            targets.Any(p =>
                                                p.StartsWith(d + "/", StringComparison.Ordinal)
                                            ),
                                            "unexpected directory: " + d
                                        );
                            }
                            using (profile?.Time("Source hash (after)"))
                                Require(
                                    Hash(source).SequenceEqual(originalHash!),
                                    "source SHA-256 unchanged"
                                );
                            Console.WriteLine(
                                "Rebuild audit passed: complete indexed file contents, boot prefix, final FST, zero padding, source SHA-256."
                            );
                        }
                    }
                    using (profile?.Time("Output durable flush"))
                        output.Flush(true);
                }
                File.Move(partial, outputPath, overwrite: false);
                created = false;
                Console.WriteLine(
                    $"Rebuild complete: {src.GameId} -> {stagedReport?.GameId ?? src.GameId}; {(stagedReport?.Operations ?? 0):N0} operations, {result.FileCount:N0} files, {result.DirectoryCount:N0} directories, {result.MovedOriginalFiles:N0} original files moved."
                );
                Console.WriteLine(
                    $"FST: 0x{src.FstOffset:X} {src.FstLength:N0}/{src.FstCapacity:N0} -> 0x{result.FstOffset:X} {result.FstLength:N0}/{result.FstCapacity:N0}."
                );
                Console.WriteLine(
                    $"Capacity {result.Capacity:N0}; file bytes {result.FileBytes:N0}; data start 0x{result.DataStart:X}; data end 0x{result.DataEnd:X}; tail padding {result.TailPadding:N0}; scratch {result.ScratchBytes:N0} bytes."
                );
                Console.WriteLine(outputPath);
                return 0;
            }
            long lastEnd = -1;
            foreach (var p in pools.OrderBy(p => p.Offset))
            {
                if (p.Length <= 0 || p.Offset < lastEnd)
                    throw new ArgumentException(
                        "Allocation pools must be positive and nonoverlapping."
                    );
                src.RegisterVerifiedFreeSpace(p.Offset, p.Length);
                CheckZero(source, p.Offset, p.Length);
                lastEnd = p.End;
            }
            Console.WriteLine(
                $"Source {src.GameId}; {source.Length:N0} bytes; steps: {steps}; explicitly approved zero-filled pools: {pools.Sum(p => p.Length):N0} bytes."
            );
            Console.WriteLine(
                "Zero-filled and unindexed does not prove a range has no game/raw-offset references. Pool safety is caller-certified."
            );
            if (pools.Count == 0)
                Console.WriteLine(
                    "No allocation pool supplied. Only in-place writes and session-reclaimed tails can be used; growth may fail."
                );
            Console.WriteLine(
                $"Definitions: DZX {plan.StagePatches.Count} ({plan.StagePatches.Sum(p => p.Changes?.Count ?? 0)} changes); BMG {plan.MessagePatches.Count} ({plan.MessagePatches.Sum(p => p.Changes?.Count ?? 0)} changes); manifest {plan.Manifest.Sum(p => p.Files?.Count ?? 0)} assets; cosmetics {plan.Cosmetics.Count} groups ({plan.Cosmetics.Sum(p => p.TextureOptions?.Count ?? 0)} operations)."
            );
            byte[]? sourceHash = null;
            if (audit)
                using (profile?.Time("Source hash (before)"))
                    sourceHash = Hash(source);
            RandomizerReport report;
            var expected = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            using (
                var output = new FileStream(
                    partial,
                    FileMode.CreateNew,
                    FileAccess.ReadWrite,
                    FileShare.None
                )
            )
            {
                created = true;
                using (profile?.Time("Direct source copy"))
                {
                    source.Position = 0;
                    source.CopyTo(output);
                    output.Flush();
                }
                using (var iso = new GameCubeIso(output, true))
                {
                    iso.AutoGrowFst = true;
                    foreach (var p in pools)
                        iso.RegisterVerifiedFreeSpace(p.Offset, p.Length);
                    report = new RandomizerPatcher(iso).Run(plan, PrintProgress);
                    if (audit)
                        foreach (string path in report.TargetPaths)
                            expected[path] = SHA256.HashData(iso.ExtractFile(path));
                }
                // Reopen the FST from actual written bytes even without full audit.
                using (profile?.Time("Reopened output / semantic audit"))
                using (var reopened = new GameCubeIso(output, true))
                {
                    Require(
                        reopened.GameId == report.GameId
                            && reopened.FstOffset == report.FstOffset
                            && reopened.FstLength == report.FstLength
                            && reopened.FstCapacity == report.FstCapacity,
                        "header/FST persistence"
                    );
                    foreach (
                        var e in report
                            .Commits.Where(x => x.NewOffset.HasValue)
                            .GroupBy(x => x.Target)
                            .Select(g => g.Last())
                    )
                    {
                        var f = reopened.GetFile(e.Target);
                        Require(
                            f.Offset == e.NewOffset && f.Length == e.NewLength,
                            "target extent: " + e.Target
                        );
                    }
                    if (audit)
                    {
                        Console.WriteLine(
                            "Auditing reopened targets and untouched disc regions..."
                        );
                        if (Has(RandomizerSteps.Portals))
                            Require(
                                new FieldMapPatcher(new IsoPatcher(reopened))
                                    .ReadPortalData()
                                    .SequenceEqual(FieldMapTools.GeneratePortalDataBytes()),
                                "final portal table"
                            );
                        if (Has(RandomizerSteps.Branding))
                        {
                            Require(
                                reopened.GameId == src.GameId[..4] + "99",
                                "expected branded game ID"
                            );
                            var banner = new BannerPatcher(
                                new IsoPatcher(reopened),
                                reopened.GameId[3] == 'J'
                            ).Read();
                            var m = banner.GetMetadata(plan.BannerLanguageIndex);
                            Require(
                                m.ShortName == "TP Randomizer"
                                    && m.LongName == "Twilight Princess Randomizer"
                                    && m.ShortMaker == "ZSRTP"
                                    && m.LongMaker == "ZSRTP",
                                "banner metadata"
                            );
                            byte[] writtenBanner = banner.ToArray();
                            banner.ImportBmp(ReadAsset("game_banner.bmp"));
                            Require(
                                writtenBanner.SequenceEqual(banner.ToArray()),
                                "banner image matches requested BMP"
                            );
                        }
                        var targets = report.TargetPaths.ToHashSet(StringComparer.Ordinal);
                        var allowed = new List<(long Start, long End)>
                        {
                            (0x424, 0x430),
                            (src.FstOffset, src.FstOffset + src.FstCapacity),
                            (reopened.FstOffset, reopened.FstOffset + reopened.FstCapacity),
                        };
                        if (Has(RandomizerSteps.Branding))
                            allowed.Add((4, 6));
                        allowed.AddRange(pools.Select(p => (p.Offset, p.End)));
                        foreach (var f in src.GetFiles())
                        {
                            var final = reopened.GetFile(f.Path);
                            if (!targets.Contains(f.Path))
                                Require(
                                    final.Offset == f.Offset && final.Length == f.Length,
                                    "unrelated file extent: " + f.Path
                                );
                            else
                                allowed.Add((f.Offset, f.Offset + f.Length));
                        }
                        foreach (var f in reopened.GetFiles())
                        {
                            if (!src.FileExists(f.Path))
                                Require(targets.Contains(f.Path), "unexpected new file: " + f.Path);
                            if (targets.Contains(f.Path))
                            {
                                allowed.Add((f.Offset, f.Offset + f.Length));
                                Require(
                                    SHA256
                                        .HashData(reopened.ExtractFile(f.Path))
                                        .SequenceEqual(expected[f.Path]),
                                    "persisted target bytes: " + f.Path
                                );
                            }
                        }
                        foreach (string dir in src.GetDirectories())
                            Require(
                                reopened.DirectoryExists(dir),
                                "original directory removed: " + dir
                            );
                        foreach (string dir in reopened.GetDirectories())
                            if (!src.DirectoryExists(dir))
                                Require(
                                    targets.Any(p =>
                                        p.StartsWith(dir + "/", StringComparison.Ordinal)
                                    ),
                                    "unexpected directory: " + dir
                                );
                        CompareOutside(source, output, allowed);
                        using (profile?.Time("Source hash (after)"))
                            Require(
                                Hash(source).SequenceEqual(sourceHash!),
                                "source SHA-256 unchanged"
                            );
                        Console.WriteLine(
                            "Audit passed: target hashes, original source SHA-256, unrelated extents and disc bytes outside authorized regions."
                        );
                    }
                }
                using (profile?.Time("Output durable flush"))
                    output.Flush(true);
            }
            File.Move(partial, outputPath, overwrite: false);
            created = false;
            Console.WriteLine(
                $"Complete: {report.OriginalGameId} -> {report.GameId}; {report.Operations:N0} operations, {report.ChangedCommits:N0} changed commits, {report.RelocatedCommits:N0} relocated commits."
            );
            Console.WriteLine(
                $"FST: 0x{report.OriginalFstOffset:X} {report.OriginalFstLength:N0}/{report.OriginalFstCapacity:N0} -> 0x{report.FstOffset:X} {report.FstLength:N0}/{report.FstCapacity:N0}."
            );
            Console.WriteLine(
                $"Verified free bytes: {report.InitialFreeBytes:N0} -> {report.FinalFreeBytes:N0}; net consumed {report.NetFreeBytesConsumed:N0}; minimum observed {report.MinimumObservedFreeBytes:N0}; largest remaining range {report.LargestFreeRange:N0}; ranges {report.FreeRangeCount}; elapsed patch time {report.Elapsed}."
            );
            Console.WriteLine(outputPath);
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e);
            if (created && partial != null)
                try
                {
                    File.Delete(partial);
                    Console.Error.WriteLine("Discarded incomplete working image: " + partial);
                }
                catch (Exception cleanup)
                {
                    Console.Error.WriteLine(
                        "Discard the incomplete image manually: " + partial + "; " + cleanup.Message
                    );
                }
            return 1;
        }
        finally
        {
            profile?.Print(Console.Out);
        }
    }

    private static void PrintProgress(RandomizerProgress p)
    {
        if (!p.Completed)
            Console.WriteLine($"[{p.Step}] {p.Target}: {p.Operations} operation(s)...");
        else if (!p.HasPhysicalOffsets)
            Console.WriteLine(
                $"  {(p.Changed == true ? "staged" : "unchanged")} {p.OldLength?.ToString("N0") ?? "new"} -> {p.NewLength?.ToString("N0") ?? "header"}; planned FST {p.FstLength:N0}/{p.FstCapacity:N0}"
            );
        else
            Console.WriteLine(
                $"  {(p.Changed == true ? "changed" : "unchanged")} {(p.OldLength.HasValue ? p.OldLength.Value.ToString("N0") : "new")} -> {p.NewLength?.ToString("N0") ?? "header"}; {(p.Relocated ? "relocated; " : "")}free {p.FreeBytes:N0}; largest {p.LargestFreeRange:N0}; FST {p.FstLength:N0}/{p.FstCapacity:N0}"
            );
    }

    private static long Hex(string text)
    {
        return long.Parse(
            text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? text[2..] : text,
            NumberStyles.AllowHexSpecifier,
            CultureInfo.InvariantCulture
        );
    }

    private static byte[] Hash(Stream s)
    {
        s.Position = 0;
        return SHA256.HashData(s);
    }

    private static void Require(bool ok, string text)
    {
        if (!ok)
            throw new InvalidDataException("Audit failed: " + text);
    }

    private static void CheckZero(Stream s, long offset, long length)
    {
        byte[] b = new byte[1024 * 1024];
        s.Position = offset;
        while (length > 0)
        {
            int n = (int)Math.Min(b.Length, length);
            s.ReadExactly(b.AsSpan(0, n));
            int bad = b.AsSpan(0, n).IndexOfAnyExcept((byte)0);
            if (bad >= 0)
                throw new InvalidDataException(
                    $"Pool contains nonzero byte at 0x{s.Position - n + bad:X}."
                );
            length -= n;
        }
    }

    private static void CompareOutside(
        Stream source,
        Stream output,
        List<(long Start, long End)> allowed
    )
    {
        Require(source.Length == output.Length, "disc length");
        byte[] a = new byte[1024 * 1024],
            b = new byte[a.Length];
        void Compare(long start, long end)
        {
            source.Position = output.Position = start;
            while (start < end)
            {
                int n = (int)Math.Min(a.Length, end - start);
                source.ReadExactly(a.AsSpan(0, n));
                output.ReadExactly(b.AsSpan(0, n));
                if (!a.AsSpan(0, n).SequenceEqual(b.AsSpan(0, n)))
                {
                    int bad = 0;
                    while (a[bad] == b[bad])
                        bad++;
                    throw new InvalidDataException($"Unexpected disc change at 0x{start + bad:X}.");
                }
                start += n;
            }
        }
        long cursor = 0;
        foreach (var r in allowed.OrderBy(x => x.Start))
        {
            Require(r.Start >= 0 && r.End >= r.Start && r.End <= source.Length, "authorized range");
            if (r.Start > cursor)
                Compare(cursor, r.Start);
            cursor = Math.Max(cursor, r.End);
        }
        Compare(cursor, source.Length);
    }
}
