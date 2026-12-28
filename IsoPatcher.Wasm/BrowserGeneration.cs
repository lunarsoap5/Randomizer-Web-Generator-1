using System;
using System.Runtime.Versioning;
using RarcTools.GCRebuilder;
using RarcTools.Patching;
using RarcTools.Storage;

namespace RarcTools.Browser;

[SupportedOSPlatform("browser")]
public static class BrowserGeneration
{
    // This is the future worker host's synchronous invocation boundary, not a JSExport yet.
    // A future JSExport will construct the plan from public inputs and call this method.
    public static StreamedGeneration.Result Run(
        int sourceId,
        int scratchId,
        int outputId,
        RandomizerPlan plan,
        long capacity = GameCubeIso.FullDiscSize,
        bool audit = true,
        Action<RandomizerProgress>? patchProgress = null,
        Action<int, int, string>? rebuildProgress = null
    )
    {
        if (sourceId == scratchId || sourceId == outputId || scratchId == outputId)
        {
            throw new ArgumentException("Storage handles must be distinct.");
        }

        using var source = new OpfsStream(new BrowserOpfsFile(sourceId));
        using var scratch = new OpfsStream(new BrowserOpfsFile(scratchId));
        using var output = new OpfsStream(new BrowserOpfsFile(outputId));

        if (source.CanWrite || !scratch.CanWrite || !output.CanWrite)
        {
            throw new ArgumentException("Incorrect storage permissions.");
        }
        return StreamedGeneration.Run(
            source,
            scratch,
            output,
            plan,
            capacity,
            audit,
            patchProgress,
            rebuildProgress
        );
    }
}
