import fs from 'fs-extra';
import path from 'path';
import { resolveOutputPath } from './config';
import { isSeedId } from './security';

const MAX_RECORD = 16 * 1024 * 1024;
const hiddenSeed = '(hidden for race seeds)';
type JsonRecord = Record<string, any>;
function object(value: unknown): value is JsonRecord {
  return value !== null && typeof value === 'object' && !Array.isArray(value);
}
function text(value: unknown): string {
  if (typeof value !== 'string') throw new Error('Invalid seed record.');
  return value;
}
function nullableText(value: unknown): string | null {
  return value == null ? null : text(value);
}
export function raceFlag(record: unknown): boolean {
  if (!object(record) || !object(record.input) ||
      (record.input.race !== 0 && record.input.race !== 1))
    throw new Error('Invalid seed race classification.');
  return record.input.race === 1;
}
export function readSeedRecord(id: string): JsonRecord {
  if (!isSeedId(id)) throw new Error('Invalid seed ID.');
  const file = resolveOutputPath('seeds', id, 'input.json');
  const stat = fs.statSync(file);
  if (!stat.isFile() || stat.size < 1 || stat.size > MAX_RECORD)
    throw new Error('Invalid seed record.');
  const raw = JSON.parse(fs.readFileSync(file, 'utf8'));
  raceFlag(raw);
  return raw;
}
export function assertPrivateOutputRoot(publicRoot: string) {
  const privateRoot = fs.realpathSync(resolveOutputPath());
  const served = fs.realpathSync(publicRoot);
  const contains = (parent: string, child: string) => {
    const relative = path.relative(parent, child);
    return relative === '' || (!path.isAbsolute(relative) && relative !== '..' && !relative.startsWith('..' + path.sep));
  };
  if (contains(served, privateRoot) || contains(privateRoot, served))
    throw new Error('Private generator data must not overlap the public static web root.');
}
// Never serialize the persisted record wholesale, even for normal seeds.
export function publicSeedInput(record: JsonRecord) {
  const race = raceFlag(record);
  if (!object(record.meta) || !object(record.output)) throw new Error('Invalid seed record.');
  return {
    version: text(record.version),
    meta: { ts: text(record.meta.ts), imgVer: nullableText(record.meta.imgVer), gitCmt: nullableText(record.meta.gitCmt) },
    input: { settings: text(record.input.settings), seed: race ? hiddenSeed : text(record.input.seed), race: race ? 1 : 0 },
    output: { name: text(record.output.name), wiiName: nullableText(record.output.wiiName) }
  };
}
// These are input-derived, public options in SeedGenResults.SSettingsToDetailedDict.
// Add future explicitly public settings here; never forward arbitrary race output keys.
const publicSettingKeys = [
  'logicRules', 'castleRequirements', 'castleRequirementCount', 'palaceRequirements',
  'faronWoodsLogic', 'shuffleGoldenBugs', 'shuffleSkyCharacters', 'shuffleNpcItems',
  'shufflePoes', 'shuffleShopItems', 'shuffleHiddenSkills', 'itemScarcity',
  'damageMagnification', 'bonksDoDamage', 'shuffleFusedShadows', 'shuffleMirrorShards',
  'ftSmallKeySettings', 'gmSmallKeySettings', 'lbtSmallKeySettings', 'agSmallKeySettings',
  'sprSmallKeySettings', 'totSmallKeySettings', 'citsSmallKeySettings', 'potSmallKeySettings',
  'hcSmallKeySettings', 'ftBigKeySettings', 'gmBigKeySettings', 'lbtBigKeySettings',
  'agBigKeySettings', 'sprBigKeySettings', 'totBigKeySettings', 'citsBigKeySettings',
  'potBigKeySettings', 'hcBigKeySettings', 'ftMapAndCompassSettings', 'gmMapAndCompassSettings',
  'lbtMapAndCompassSettings', 'agMapAndCompassSettings', 'sprMapAndCompassSettings', 'totMapAndCompassSettings',
  'citsMapAndCompassSettings', 'potMapAndCompassSettings', 'hcMapAndCompassSettings', 'skipPrologue',
  'faronTwilightCleared', 'eldinTwilightCleared', 'lanayruTwilightCleared', 'skipMdh',
  'skipMinorCutscenes', 'skipMajorCutscenes', 'fastIronBoots', 'quickTransform',
  'transformAnywhere', 'walletSize', 'autoFillWallet', 'modifyShopModels',
  'trapFrequency', 'barrenDungeons', 'goronMinesEntrance', 'skipLakebedEntrance',
  'skipArbitersEntrance', 'skipSnowpeakEntrance', 'skipGroveEntrance', 'totEntrance',
  'skipCityEntrance', 'instantText', 'openMap', 'increaseSpinnerSpeed',
  'openDot', 'noSmallKeysOnBosses', 'startingToD', 'hintDistribution',
  'randomizeStartingPoint', 'shuffleHiddenRupees', 'ftShortcut', 'gmShortcut',
  'lbtShortcut', 'agShortcut', 'sprShortcut', 'citsBridgeShortcut',
  'citsFanShortcut', 'potShortcut', 'hcShortcut', 'iliaQuest',
  'mirrorChamberEntrance', 'shuffleDungeonEntrances', 'shuffleFreestandingRupees', 'decoupleEntrances',
  'unpairEntrances', 'castleBKRequirements', 'castleBKRequirementCount', 'skipBridgeDonation',
  'maloShopDonation', 'hintImportance', 'noPlandoHints', 'adjustHintsForCompletionists',
  'hintDungeonEntrances', 'shuffleFishJournals', 'shuffleLegendaryLoach', 'chestSizeMatchesContent',
  'shuffleGrottoEntrances', 'shuffleCaveEntrances', 'shuffleOneWayEntrances', 'shuffleInteriorEntrances',
  'shuffleBossEntrances', 'shuffleExteriorEntrances', 'shuffleAnimalConversations', 'spawnGWolves',
  'shuffleMinigames', 'affordableDonations', 'alwaysGreatSpin', 'startingItems',
  'excludedChecks', 'logicalTricks',
];
const primitive = (value: unknown) => typeof value === 'string' || typeof value === 'boolean' ||
  (typeof value === 'number' && Number.isFinite(value));
export function publicSpoiler(record: JsonRecord, generatorJson: string, id: string) {
  const input = publicSeedInput(record);
  const race = input.input.race === 1;
  const data = JSON.parse(generatorJson);
  if (!object(data) || data.isRaceSeed !== race || !object(data.settings) ||
      !object(data.meta) || data.meta.seedId !== id ||
      Object.prototype.hasOwnProperty.call(data, 'raceSeedFullSpoiler'))
    throw new Error('Invalid public spoiler response.');
  const settings: JsonRecord = {};
  for (const key of publicSettingKeys) {
    if (!Object.prototype.hasOwnProperty.call(data.settings, key)) continue;
    const value = data.settings[key];
    if (primitive(value) || (['startingItems', 'excludedChecks', 'logicalTricks'].includes(key) &&
        Array.isArray(value) && value.every(primitive))) settings[key] = value;
  }
  const safe = {
    playthroughName: input.output.name, wiiPlaythroughName: input.output.wiiName,
    isRaceSeed: race, seedString: input.input.seed, settingsString: input.input.settings, settings,
    meta: { seedId: id, timestamp: input.meta.ts, imageVersion: input.meta.imgVer, gitCommit: input.meta.gitCmt },
    version: text(data.version)
  };
  if (race) return safe;
  // Retain ordinary spoiler functionality. These fields are never copied for a race.
  return { ...safe, requiredDungeons: data.requiredDungeons, shuffledEntrances: data.shuffledEntrances,
    itemPlacements: data.itemPlacements, hints: data.hints, spheres: data.spheres };
}
