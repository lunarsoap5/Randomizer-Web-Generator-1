using System;
using TPRandomizer.Assets.CLR0;

namespace TPRandomizer
{
    // All game-specific mappings live here. No browser-supplied paths, arbitrary
    // operations, or guesses translating legacy runtime actor hashes to ISO targets.
    internal static class IsoPatchBindings
    {
        // Placeholder mappings: author verified check-to-archive and message index
        // bindings for the new seed format here. The old metadata does not establish
        // these addresses. Empty lists are valid inputs during framework development.
        private static readonly IsoStageItemBinding[] StageItems =
            Array.Empty<IsoStageItemBinding>();
        private static readonly IsoMessageBinding[] Messages = Array.Empty<IsoMessageBinding>();

        private static IsoRgba ReadRgb(Clr0Entry entry)
        {
            if (entry == null)
                return null;
            if (entry.recolorType != RecolorType.Rgb)
                throw new InvalidOperationException("Expected resolved RGB setting.");
            uint rgb = entry.getResult().basicDataEntry;
            return new IsoRgba((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        }

        // Explicit framework publication. Keep this mode while developing mappings;
        // VerifiedComplete records actual gameplay/coverage review, not a serializer requirement.
        internal static IsoPatchCoverage Coverage
        {
            get { return IsoPatchCoverage.FrameworkReference; }
        }

        // Single extension point for cosmetics, DZX and BMG. Both this mapping
        // and seed serialization receive the same loaded results and decoded settings.
        internal static void Populate(
            IsoPatchPlan plan,
            SeedGenResults results,
            FileCreationSettings settings
        )
        {
            PopulateCosmetics(plan, settings);
            foreach (var target in StageItems)
                plan.AddStageItem(target, results.itemPlacements);
            foreach (var target in Messages)
                plan.AddMessage(target, results.itemPlacements);
        }

        // Race reference output can depend on user cosmetics, never item placements.
        internal static void PopulateCosmetics(IsoPatchPlan plan, FileCreationSettings settings)
        {
            IsoTextureMapping.Add(plan, settings);
            // Populate cosmetics here.
        }
    }
}
