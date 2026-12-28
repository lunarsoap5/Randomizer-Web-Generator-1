using System;
using System.IO;

namespace TPRandomizer
{
    // Code-owned declaration, not a request parameter, environment switch,
    // count heuristic, or a claim that the targets have been validated.
    internal enum IsoPatchCoverage
    {
        Incomplete,
        VerifiedComplete,
        FrameworkReference,
    }

    internal sealed class IsoGenerationBundle
    {
        private readonly byte[] seed;
        private readonly IsoPatchCoverage coverage;
        internal IsoPatchSections Draft { get; }
        internal int SeedLength
        {
            get { return seed.Length; }
        }

        internal IsoGenerationBundle(
            byte[] seedBytes,
            IsoPatchSections draft,
            IsoPatchCoverage coverage
        )
        {
            if (
                seedBytes == null
                || seedBytes.Length == 0
                || seedBytes.Length > IsoGenerationData.MaxSeedBytes
            )
                throw new InvalidDataException("Invalid seed length.");
            if (draft == null || !Enum.IsDefined(coverage))
                throw new InvalidDataException("Invalid ISO generation bundle.");
            seed = (byte[])seedBytes.Clone();
            Draft = draft;
            this.coverage = coverage;
        }

        // Mode 1 means the explicitly selected plan can be applied, not that gameplay
        // coverage has been established. Incomplete remains fail-closed.
        internal IsoGenerationData RequireResolved()
        {
            if (
                coverage != IsoPatchCoverage.VerifiedComplete
                && coverage != IsoPatchCoverage.FrameworkReference
            )
                throw new InvalidOperationException("ISO patch mappings are incomplete.");
            return new IsoGenerationData(
                seed,
                true,
                Draft.CosmeticsJson,
                Draft.DzxJson,
                Draft.BmgJson
            );
        }
    }

    internal static class IsoGenerationComposer
    {
        internal static IsoGenerationBundle Compose<TResult, TSettings>(
            TResult results,
            TSettings settings,
            IsoPatchCoverage coverage,
            Action<IsoPatchPlan, TResult, TSettings> populate,
            Func<TResult, TSettings, byte[]> serializeSeed
        )
        {
            if (!Enum.IsDefined(coverage))
                throw new InvalidDataException("Invalid patch coverage.");
            ArgumentNullException.ThrowIfNull(results);
            ArgumentNullException.ThrowIfNull(settings);
            ArgumentNullException.ThrowIfNull(populate);
            ArgumentNullException.ThrowIfNull(serializeSeed);

            // Fresh plan per invocation. Snapshot BEFORE the legacy serializer
            // can change static state / the loaded placement data. If mapping
            // fails, do not generate a misleading seed-only fallback.
            var plan = new IsoPatchPlan();
            populate(plan, results, settings);
            IsoPatchSections draft = plan.Build();
            byte[] seed = serializeSeed(results, settings);
            return new IsoGenerationBundle(seed, draft, coverage);
        }
    }
}
