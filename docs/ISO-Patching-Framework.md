# ISO patching framework — developer handbook

All C# code builds from Randomizer-Web-Generator-1. Decompimizer owns
the C++ game code and static binary patch creation. The server provides
seed bytes and resource operations; the base ISO is never uploaded as part
of the generation workflow. The browser owns local ISO IO and download.

## 1. Seed serialization

The ordinary seed byte entry point is
**Generator/Assets/SeedData.cs → GenerateSeedDataBytes(SeedGenResults,
FileCreationSettings)**. It is called from
**Generator/Randomizer.cs → SerializeIsoSeedBytes**. Keep the new binary
serialization in SeedData.cs and implement the matching reader in the
game code. The reviewed checkout calls SeedData instead of returning the
old ordinary reference array. The test seed layout and mappings remain
game-specific work; successful ISO creation is not proof of full item
randomization coverage.

The serializer receives the already-loaded results and decoded settings.
The byte array is opaque to WASM and is inserted at mod/seed.bin in the
output ISO. It may vary in length (1 byte through 64 MiB, subject to the
total asset budget). There is no need to change the WASM transport or
resource plan simply because the seed binary layout changes. There is no
server-side intermediate ISO or seed.bin file required by the transport.

The native command generate_resolved_iso_data loads the seed once,
decodes file creation settings, snapshots independent cosmetic, DZX and
BMG operation arrays and serializes the seed bytes. Empty lists are
valid. No legacy GCI or dynamically constructed DOL patch is needed.
Incomplete coverage still fails closed; FrameworkReference and
VerifiedComplete permit resolved frame composition, not a guarantee of
gameplay coverage. Keep the declaration honest.

**Race policy:** in the reviewed checkout, SerializeIsoSeedBytes returns
IsoReferenceSeed.Create() for race seeds, and PopulateRaceReference
calls PopulateCosmetics only. The HTTP handler independently permits
only the reference array 00 01 02 03 04 05 06 07 and empty dynamic
DZX/BMG arrays for race seeds. The spoiler page is separately redacted.
Ordinary seed bytes may be changed independently. Before enabling actual
race item data, review the disclosure to ISO recipients and update the
native and HTTP policy together; a hidden spoiler page does not make
an ISO's contents private.

## 2. Trace the call chain

There are **two C# entry points**, native server and browser WASM:

| Order | File / function | Responsibility |
|---|---|---|
| 1 | packages/client/getseed.html, getseed.js | Seed page and cosmetic UI; shared.js encodes fcSettings |
| 2 | packages/client/js/iso-patcher/app.mjs | Select vanilla ISO; obtain fcSettings; ask for resolved data and post worker job |
| 3 | packages/client/js/iso-patcher/iso-data.mjs | POST /api/final/resolved-iso-data (seedId, fileCreationSettings); verify frame |
| 4 | packages/server/src/server.ts → api/resolvedIsoData.ts → finalProcess.ts | Auth/origin/rate limits, completed seed and race classification, child process, frame validation |
| 5 | Generator/Program.cs → Worker.cs, command generate_resolved_iso_data | Native C# command entry |
| 6 | Generator/Randomizer.cs: GenerateResolvedIsoData → BuildIsoGeneration → WithIsoSeed → ComposeIsoGeneration | Load saved seed, decode settings using FileCreationSettings.FromString, compose plan and seed |
| 7 | Generator/IsoGenerationComposer.cs → IsoPatchBindings.cs / SerializeIsoSeedBytes → SeedData.cs | Independent per-request resource lists and opaque bytes |
| 8 | Generator/IsoGenerationData.cs | Return length-framed binary containing seed and three UTF-8 JSON arrays; HTTP no-store response and SHA-256 headers |
| 9 | packages/client/js/iso-patcher/worker.mjs → pipeline.mjs / gecko-worker.mjs | Verify runtime/catalog, apply designated static patch to local vanilla ISO |
| 10 | packages/client/js/iso-patcher/pipeline.mjs → IsoPatcher.Wasm/BrowserHost.cs: RunResolved | **JSExport C# WASM entry point**; OPFS stream IDs, baseline definitions and resolved lists |
| 11 | IsoPatcher.Wasm/BrowserHost.cs → ResolvedPlan.cs → BrowserGeneration.cs: Run | Validate plan, merge baseline and dynamic DZX/BMG, inject seed as an in-memory asset |
| 12 | IsoPatcher/tools/Patching/RandomizerPatcher.cs and other patcher classes | Resource operations, archive serialization and streamed ISO rebuild/audit |
| 13 | packages/client/js/iso-patcher/download.mjs / download-sw.js | Verified output delivery and OPFS cleanup |

Editable browser modules live directly in packages/client/js/iso-patcher.
The generated _framework, upstream, public, patches, patch-catalog.json,
and release-manifest.json are staged alongside them by yarn build:wasm.
The Docker build does its own locked publish and staging from source.
Do not hand-edit generated files. The worker does not
call the native generator and does not send the ISO to the server.
The C# resource patcher does not edit the DOL; Gecko applies the static
game-code delta before C# starts. Neither mod.rel nor boot.rel are installed.
GCI packaging and runtime delta construction are retired.

## 3. Resource plan examples

Add dynamic operations in `Generator/IsoPatchBindings.cs: Populate` for
ordinary seeds. Cosmetics shared by both seed types belong in
`PopulateCosmetics`. The builder serializes changes into separate arrays
in the frame; there is no need to create intermediate JSON files on disk.
Static definitions instead go in `IsoPatcher/patch_files/dzx_patches.jsonc`
and `bmg_patches.jsonc`. These apply before dynamic operations of the same
type. Do not use static definitions for player-specific item placements.

The paths, coordinates, indices, IDs, fields and opcodes below are synthetic
authoring examples. They are not verified targets or executable game
instructions. Inspect the actual patched ISO and its resource structures
before entering real metadata. Do not paste them directly into production.

### DZX — stage and room edits

```csharp
string room = IsoDzxPlan.Room("F_EXAMPLE", 3);
string stage = IsoDzxPlan.Stage("F_EXAMPLE");

// Explicit table index, then exact field expected by the codec.
plan.Stages.Add(room, IsoDzxOption.ModifyAt("TRES", 0,
    new { Item = 17 }));

// Or use the resolved item for a check in the saved randomizer result.
plan.Stages.AddItemAt(room, "TRES", 1, "Item", 42,
    results.itemPlacements);

// Group ordered operations on another archive.
plan.Stages.AddGroup(stage,
    IsoDzxOption.ModifyAt("SCLS", 0, new { Start = 9 }),
    IsoDzxOption.Add("LBNK", new {
        field_0x0 = 8, field_0x1 = 7, field_0x2 = 6
    }),
    IsoDzxOption.ModifyAt("ACT1", 0, new { param_2 = 17 }),
    IsoDzxOption.RemoveAt("MEM0", 1));
```

Use Modify/Remove with a supported named selector, or ModifyAt/RemoveAt
with an explicit zero-based entry index. A tag such as ACT1 addresses a
specific layer; preserve the intended order when adding/removing entries.
ModifyChunk covers supported complex MPAT/MPA0 data. Inspect exact field
names in `IsoPatcher/class_defs/DZX.cs`, `tools/libstage/libstage.cs`,
`tools/Patching/StagePatcher.cs` and its extended change helper.
An old actor hash is not a new index. Do not guess mappings.
The actual patch codec validates target existence and fields.

### BMG — messages, FLW1, FLI1

```csharp
string bmg = "res/Msgus/Example/example.bmg";

// MID1 message ID (24-bit) and sub-ID (8-bit).
plan.Messages.Add(bmg,
    IsoBmgOption.ModifyId(291, 1, new[] { "Example text" }));

// Or select by hexadecimal zero-based INF1 row.
plan.Messages.Add(bmg,
    IsoBmgOption.ModifyAt("0x1", new[] { "Another line" }));

// Add a message; full attribute payload must match INF1 stride.
plan.Messages.Add(bmg,
    IsoBmgOption.Add(900, 0, new[] { "Example {1A05000002}" },
        "00000000"));

// Modify an existing FLW1 row and its branch-index row.
plan.Messages.Add(bmg,
    IsoBmgOption.ModifyFlow("0x0",
        row: "0102030405060708", branchIndex: "0001"));

// Append rows to the existing tables (indices are independent).
plan.Messages.Add(bmg,
    IsoBmgOption.AppendFlow(
        new[] { "1112131415161718" },
        new[] { "FFFF" }));

// Replace an existing full eight-byte FLI1 raw record.
plan.Messages.Add(bmg,
    IsoBmgOption.ModifyFlowEntry("0x0", "0102030405060708"));
```

Hex strings have no spaces or 0x prefix for raw records; the selectors
use a 0x prefix. FLW1 rows are 8 bytes (16 hex digits), index-table rows
2 bytes (4 digits), and the typed FLI1 factory replaces an existing full
8-byte record. FLW1 can append and modify; FLI1 resizing/add/remove is NOT
implemented. The tool does not interpret flow opcodes or automatically
repair message ordinals, branch targets, or other cross-references.
FLW1 append also depends on the existing section layout/padding; inspect
and test the actual message resource. FLI1 remains opaque raw data.
RemoveId/RemoveAt exist for messages; explicitly review ordinal shifts
before allowing them. Attribute examples above assume INF1 stride 8,
so four attribute bytes follow the offset. Text arrays preserve intended
control-code syntax (see bmgtools.cs). Codecs are
`IsoPatcher/tools/BMGTools/bmgtools.cs`,
`tools/Patching/MessagePatcher.cs` and `BmgMessageChanges.cs`.

### Cosmetics — from decoded RGB or a resolved color

```csharp
var rgb = new IsoRgba(40, 160, 220);
const string archive = "res/Object/EXAMPLE.arc";

plan.Cosmetics.AddGroup(archive,
    IsoCosmeticOption.Greyscale("timg/example.bti", 0, rgb),
    IsoCosmeticOption.Palette("bmdr/example.bmd", 2,
        new IsoRgba(255, 0, 0), rgb, tolerance: 25),
    IsoCosmeticOption.Hue("bdl/example.bdl", 2,
        new IsoRgba(255, 0, 0), rgb, 25,
        IsoRecolorMode.MatchingTextureName),
    IsoCosmeticOption.Material("bmdr/example.bmd",
        IsoTextureIndex.Material(3, tev: 1), rgb));
```

The reviewed implementation is IsoPatchBindings.PopulateCosmetics →
IsoTextureMapping.Add, which decodes settings with CLR0.ReadRgb and
adds only the selected colors. CLR0.GenerateRandomColor supplies a
random IsoRgba when needed. Use one generated color for related model
textures and materials. Group related operations with plan.Cosmetics.AddGroup
or add individually with plan.AddTexture; the plan groups archive edits.
Do not submit unselected cosmetic changes.
The packed MAT3 selector is hex `0xFFFF0103`: high byte reserved, konst byte FF (skip), TEV byte 01,
material index 03. Register indices 0–3 or FF are valid; at least one must
be selected. Ordinary TEX1 uses texture index, standalone BTI must use
index 0 and SelectedIndex. Other modes are SharedImageGroup and
MatchingTextureName. The wire TextureIndex is an eight-digit hex string.
See `Generator/IsoCosmeticPlan.cs` and
`IsoPatcher/tools/Patching/ModelPatcher.cs` for the actual options.

Working authoring examples (reference snippets; not standalone projects):
- examples/ReferenceGeneration.cs.txt (opaque seed arrays).
- examples/ReferenceMappings.cs.txt and AdditionalExamples.cs.txt
  (DZX, messages and cosmetics).
- Historical executable Phase 12H.4.2, Phase 12E and other regression
  fixtures are in the external test archive. See Development-Tools.md.

## 4. Maintenance boundaries

For a new seed ABI, edit native serialization and the game code's reader.
For new check resource targets, edit typed mappings only where needed.
For new cosmetics settings, change the shared.js encoder,
Generator/Logic/FileCreationSettings.cs and corresponding settings/UI
and mapping together. Existing audio options are deferred.
For a new game revision, supply the matching static binary delta under
patches/, matching patch-catalog.json hashes, and game resource
definitions; update the native region guard as appropriate. Never guess
revision support. The reviewed checkout accepts GC_USA only. For a different BMG or DZX codec feature, add focused
codec tests before applying it to actual resources.

The deployment simplification did not change randomization logic, add
SQLite, or migrate existing seed records. A new valid seed payload
does not depend on the mapping lists being populated. Separate release
verification (browser, game ABI, provenance, dependency audit, container
and deployment) from whether the ISO framework itself can generate files.

## 5. Build and release

Use yarn build:wasm for local browser work, or yarn build for the complete
container. See [getting started](getting-started.md), [Docker deployment](docker.md),
and [integrity checks](Development-Tools.md).
