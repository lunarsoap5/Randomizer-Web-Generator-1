using RarcTools.GCRebuilder;
using RarcTools.Patching;

namespace RarcTools.Storage;

/// <summary>Platform-neutral entry point for caller-owned source, scratch and output streams.
/// Caller closes and publishes only on success; on failure discard scratch and output.</summary>
public static class StreamedGeneration
{
    public sealed record Result(RandomizerReport? Patch, IsoOverlay.RebuildResult Rebuild);

    public static Result Run(
        Stream source,
        Stream scratch,
        Stream output,
        RandomizerPlan plan,
        long capacity = GameCubeIso.FullDiscSize,
        bool audit = true,
        Action<RandomizerProgress>? patchProgress = null,
        Action<int, int, string>? rebuildProgress = null
    )
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(scratch);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(plan);
        if (
            ReferenceEquals(source, scratch)
            || ReferenceEquals(source, output)
            || ReferenceEquals(scratch, output)
            || !output.CanRead
            || !output.CanWrite
            || !output.CanSeek
            || output.Length != 0
        )
            throw new ArgumentException(
                "Distinct source, empty scratch and empty read/write output required."
            );
        if ((plan.Steps & ~RandomizerSteps.All) != 0)
            throw new ArgumentException("Invalid steps.");
        using var overlay = new IsoOverlay(source, scratch, leaveOpen: true);
        if (
            plan.Steps != RandomizerSteps.None
            && overlay.GameId.EndsWith("99", StringComparison.Ordinal)
            && (plan.Steps & (RandomizerSteps.Stages | RandomizerSteps.Messages)) != 0
        )
            throw new InvalidDataException("Use fresh resources for stage/message patches.");
        var patch =
            plan.Steps == RandomizerSteps.None
                ? null
                : new RandomizerPatcher(overlay).Run(plan, patchProgress);
        var rebuild = overlay.Rebuild(output, capacity, audit, rebuildProgress);
        output.Flush();
        return new(patch, rebuild);
    }
}
