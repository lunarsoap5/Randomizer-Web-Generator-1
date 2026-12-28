namespace TPRandomizer.Assets
{
    using System;
    using System.Collections.Generic;
    using System.ComponentModel.DataAnnotations.Schema;
    using System.IO;
    using System.Linq;
    using System.Reflection;
    using Newtonsoft.Json;
    using TPRandomizer.Assets.CLR0;
    using TPRandomizer.FcSettings.Enums;
    using TPRandomizer.SSettings.Enums;
    using TPRandomizer.Util;

    /// <summary>
    /// summary text.
    /// </summary>
    public class SeedData
    {
        // See <add_documentation_reference_here> for the flowchart for
        // determining if you should increment the major or minor version.
        public static readonly UInt16 VersionMajor = 1;
        public static readonly UInt16 VersionMinor = 4;
        public static readonly UInt16 VersionPatch = 0;

        // For convenience. This does not include any sort of leading 'v', so
        // add that where you use this variable if you need it.
        public static readonly string VersionString = $"{VersionMajor}.{VersionMinor}";

        private static List<byte> CheckDataRaw = new();
        private static List<byte> BannerDataRaw = new();

        private static List<byte> GCIDataRaw = new();
        private static SeedHeader SeedHeaderRaw = new();
        public static readonly int DebugInfoSize = 0x20;
        public static readonly int ImageDataSize = 0x1400;
        private static readonly short SeedHeaderSize = 0x160;
        private static short MessageHeaderSize = 0xC;
        private SeedGenResults seedGenResults;
        public FileCreationSettings fcSettings { get; }

        private SeedData(SeedGenResults seedGenResults, FileCreationSettings fcSettings)
        {
            this.seedGenResults = seedGenResults;
            this.fcSettings = fcSettings;
        }

        public static byte[] GenerateSeedDataBytes(
            SeedGenResults seedGenResults,
            FileCreationSettings fcSettings
        )
        {
            byte[] testSeed = new byte[]
            {
                0x54,
                0x50,
                0x52,
                0x54,
                0x65,
                0x73,
                0x74,
                0x52,
                0x61,
                0x6E,
                0x64,
                0x6F,
                0x53,
                0x65,
                0x65,
                0x64,
                0x5F,
                0x61,
                0x62,
                0x63,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x01,
                0x60,
                0x03,
                0xD0,
                0x00,
                0x00,
                0x03,
                0x50,
                0x00,
                0x16,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x07,
                0xD0,
                0x01,
                0x01,
                0x7F,
                0x01,
                0x01,
                0x01,
                0x03,
                0x01,
                0x03,
                0x00,
                0x00,
                0x64,
                0x00,
                0xC8,
                0x01,
                0x2C,
                0x00,
                0x00,
                0x00,
                0x50,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0xB4,
                0x87,
                0x00,
                0x00,
                0x00,
                0xC3,
                0xC3,
                0x00,
                0x00,
                0xFF,
                0x00,
                0x64,
                0x00,
                0x78,
                0x00,
                0x00,
                0x1E,
                0x00,
                0x00,
                0x00,
                0xFF,
                0xDC,
                0x00,
                0x00,
                0x00,
                0xC3,
                0xEB,
                0x00,
                0x00,
                0xFF,
                0x00,
                0x78,
                0x00,
                0x00,
                0x00,
                0x00,
                0xAA,
                0xFF,
                0xC3,
                0x00,
                0xFF,
                0x00,
                0x00,
                0xFF,
                0x00,
                0x00,
                0xFF,
                0xFF,
                0xFF,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x2B,
                0x01,
                0x01,
                0xFF,
                0x00,
                0x1F,
                0x00,
                0x04,
                0x00,
                0x80,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x6C,
                0x69,
                0x60,
                0xFF,
                0x5B,
                0x3A,
                0x29,
                0xFF,
                0xFF,
                0x75,
                0x14,
                0xFF,
                0x7F,
                0xB5,
                0xB5,
                0xFF,
                0xF8,
                0xF3,
                0x2B,
                0xFF,
                0x30,
                0x84,
                0x46,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0xFF,
                0xFF,
                0xFF,
                0xFF,
                0x02,
                0x9E,
                0x00,
                0x00,
                0x03,
                0x64,
                0x00,
                0x00,
                0x04,
                0x66,
                0x00,
                0x00,
                0x05,
                0x4B,
                0x00,
                0x00,
                0x06,
                0x0E,
                0x00,
                0x00,
                0x07,
                0x3E,
                0x00,
                0x00,
                0x08,
                0x2B,
                0x00,
                0x00,
                0x09,
                0x2C,
                0x00,
                0x00,
                0x0A,
                0x61,
                0x00,
                0x00,
                0x0B,
                0x66,
                0x00,
                0x00,
                0x0C,
                0x61,
                0x00,
                0x00,
                0x0D,
                0x63,
                0x00,
                0x00,
                0x0E,
                0x0A,
                0x00,
                0x00,
                0x0F,
                0x16,
                0x00,
                0x00,
                0x10,
                0x1A,
                0x00,
                0x00,
                0x11,
                0x66,
                0x00,
                0x00,
                0x12,
                0x2B,
                0x00,
                0x00,
                0x13,
                0x64,
                0x00,
                0x00,
                0x14,
                0x0E,
                0x00,
                0x00,
                0x15,
                0x61,
                0x00,
                0x00,
                0x16,
                0x63,
                0x00,
                0x00,
                0x17,
                0x0E,
                0x00,
                0x00,
                0x18,
                0x0A,
                0x00,
                0x00,
                0x19,
                0x16,
                0x00,
                0x00,
                0x1A,
                0x1A,
                0x00,
                0x00,
                0x1B,
                0x30,
                0x00,
                0x00,
                0x1C,
                0x0A,
                0x00,
                0x00,
                0x1D,
                0x61,
                0x00,
                0x00,
                0x1E,
                0x0E,
                0x00,
                0x00,
                0x1F,
                0x63,
                0x00,
                0x00,
                0x20,
                0x66,
                0x00,
                0x00,
                0x00,
                0x32,
                0x00,
                0x0A,
                0x00,
                0x3C,
                0x00,
                0x1A,
                0x01,
                0x04,
                0x00,
                0x00,
                0x00,
                0x00,
                0x00,
                0x01,
                0x02,
                0x03,
                0x04,
                0x05,
                0x06,
                0x07,
                0x08,
                0x09,
                0x0A,
                0x0B,
                0x0C,
                0x0D,
                0x0E,
                0x0F,
                0x10,
                0x11,
                0x11,
                0x11,
                0x12,
                0x12,
                0x12,
                0x13,
                0x13,
                0x13,
                0x14,
                0x14,
                0x14,
                0x15,
                0x15,
                0x15,
                0x16,
                0x16,
                0x16,
                0x17,
                0x17,
                0x17,
                0x18,
                0x18,
                0x18,
                0x18,
                0x18,
                0x19,
                0x19,
                0x19,
                0x29,
                0xFF,
                0x03,
                0x04,
                0x31,
                0xFF,
                0x00,
                0x04,
                0x31,
                0x01,
                0x02,
                0x00,
                0x34,
                0xFF,
                0x02,
                0xFF,
                0x3E,
                0xFF,
                0x04,
                0xFF,
                0x1F,
                0xFF,
                0xFF,
                0xFF,
                0x2F,
                0x03,
                0xFC,
                0xFF,
                0x2D,
                0x00,
                0xFC,
                0xFF,
                0x2D,
                0x06,
                0xFC,
                0xFF,
                0x3B,
                0x00,
                0xFC,
                0xFF,
                0x38,
                0x00,
                0xFC,
                0xFF,
                0x38,
                0x03,
                0xFC,
                0xFF,
                0x2E,
                0x00,
                0xFC,
                0xFF,
                0x34,
                0x00,
                0xFC,
                0xFF,
                0x3C,
                0x04,
                0xFC,
                0xFF,
                0x2C,
                0x01,
                0xFC,
                0xFF,
                0x39,
                0x08,
                0xFC,
                0xFF,
                0x36,
                0x01,
                0xFC,
                0xFF,
                0x33,
                0x01,
                0xFC,
                0xFF,
                0x3D,
                0x00,
                0xFC,
                0xFF,
                0x32,
                0x00,
                0xFC,
                0xFF,
                0x06,
                0xFF,
                0xFF,
                0xFF,
                0x08,
                0xFF,
                0xFF,
                0xFF,
                0x07,
                0xFF,
                0xFF,
                0xFF,
                0x03,
                0xFF,
                0xFF,
                0xFF,
                0x05,
                0xFF,
                0xFF,
                0xFF,
                0x04,
                0xFF,
                0xFF,
                0xFF,
                0x00,
                0xFF,
                0xFF,
                0xFF,
                0x02,
                0xFF,
                0xFF,
                0xFF,
                0x01,
                0xFF,
                0xFF,
                0xFF,
                0x18,
                0xFF,
                0xFF,
                0xFF,
                0x1A,
                0xFF,
                0xFF,
                0xFF,
                0x19,
                0xFF,
                0xFF,
                0xFF,
                0x1B,
                0xFF,
                0xFF,
                0xFF,
                0x1D,
                0xFF,
                0xFF,
                0xFF,
                0x1C,
                0xFF,
                0xFF,
                0xFF,
                0x09,
                0xFF,
                0xFF,
                0xFF,
                0x0B,
                0xFF,
                0xFF,
                0xFF,
                0x0A,
                0xFF,
                0xFF,
                0xFF,
                0x0C,
                0xFF,
                0xFF,
                0xFF,
                0x0E,
                0xFF,
                0xFF,
                0xFF,
                0x0D,
                0xFF,
                0xFF,
                0xFF,
                0x0F,
                0xFF,
                0xFF,
                0xFF,
                0x11,
                0xFF,
                0xFF,
                0xFF,
                0x12,
                0xFF,
                0xFF,
                0xFF,
                0x10,
                0xFF,
                0xFF,
                0xFF,
                0x13,
                0xFF,
                0xFF,
                0xFF,
                0x14,
                0xFF,
                0xFF,
                0xFF,
                0x15,
                0xFF,
                0xFF,
                0xFF,
                0x16,
                0xFF,
                0xFF,
                0xFF,
                0xFF,
                0xFF,
                0xFF,
                0xFF,
                0x1F,
                0x00,
                0x00,
                0xFF,
                0x2F,
                0x03,
                0x05,
                0xFF,
                0x2D,
                0x00,
                0x00,
                0xFF,
                0x2D,
                0x06,
                0xFE,
                0xFF,
                0x3B,
                0x00,
                0x0B,
                0xFF,
                0x38,
                0x00,
                0x0F,
                0xFF,
                0x38,
                0x03,
                0x06,
                0xFF,
                0x2E,
                0x00,
                0x05,
                0xFF,
                0x34,
                0x00,
                0x85,
                0xFF,
                0x3C,
                0x04,
                0x02,
                0xFF,
                0x2C,
                0x01,
                0x1E,
                0xFF,
                0x39,
                0x08,
                0x07,
                0xFF,
                0x36,
                0x01,
                0xFE,
                0xFF,
                0x33,
                0x01,
                0x05,
                0xFF,
                0x3D,
                0x00,
                0x63,
                0xFF,
                0x32,
                0x00,
                0x00,
                0xFF,
                0x06,
                0x16,
                0x00,
                0xFF,
                0x03,
                0x01,
                0x00,
                0xFF,
                0x00,
                0x00,
                0x00,
                0xFF,
                0x18,
                0x00,
                0x00,
                0xFF,
                0x1B,
                0x00,
                0x00,
                0xFF,
                0x09,
                0x00,
                0x00,
                0xFF,
                0x0C,
                0x00,
                0x03,
                0xFF,
                0x0F,
                0x00,
                0x00,
                0xFF,
                0x14,
                0x0B,
                0x00,
                0xFF,
                0x00,
                0x00,
                0x00,
                0x00,
            };
            return testSeed;
            //SeedData seedData = new SeedData(seedGenResults, fcSettings);
            //return seedData.GenerateSeedDataBytesInternal(regionOverride, isGci);
        }

        public byte[] GenerateSeedDataBytesInternal(GameRegion regionOverride)
        {
            /*
            * General Note: offset sizes are handled as two bytes. Because of this,
            * any seed bigger than 7 blocks will not work with this method. The seed structure is as follows:
            * Seed Header
            * Seed Data
            * Check Data
            * Bgm Header
            * Bgm Data
            * Message Header
            * Message Data
            */

            // Reset buffers (needed for when generating multiple files in a
            // single request)
            CheckDataRaw = new();
            BannerDataRaw = new();
            SeedHeaderRaw = new();
            GCIDataRaw = new();

            // First we need to generate the buffers for the various byte lists that will be used to populate the seed data.
            SharedSettings randomizerSettings = Randomizer.SSettings;
            Randomizer.Items.GenerateItemPool();
            List<byte> currentSeedHeader = new();
            List<byte> currentSeedData = new();

            // If generating for all regions, we use the region passed in as an
            // argument rather than reading from fcSettings.
            GameRegion gameRegion =
                fcSettings.gameRegion == GameRegion.All ? regionOverride : fcSettings.gameRegion;

            // Validate the region without producing a legacy GCI filename suffix.
            switch (gameRegion)
            {
                case GameRegion.GC_USA:
                case GameRegion.WII_10_USA:
                case GameRegion.WII_12_USA:
                case GameRegion.GC_EUR:
                case GameRegion.WII_10_EU:
                case GameRegion.GC_JAP:
                case GameRegion.WII_10_JP:
                    break;
                default:
                    throw new Exception("Did not specify which region the output should be for.");
            }

            // Raw Check Data
            CheckDataRaw.AddRange(GeneratePatchSettings());
            CheckDataRaw.AddRange(GenerateEventFlags());
            CheckDataRaw.AddRange(GenerateRegionFlags());
            CheckDataRaw.AddRange(ParsePOEReplacements());
            CheckDataRaw.AddRange(ParseBossReplacements());
            CheckDataRaw.AddRange(ParseShopItems());
            CheckDataRaw.AddRange(ParseEventItems());
            CheckDataRaw.AddRange(ParseFlagItems());
            CheckDataRaw.AddRange(ParseStartingItems());
            while (CheckDataRaw.Count % 0x10 != 0)
            {
                CheckDataRaw.Add(Converter.GcByte(0x0));
            }

            GCIDataRaw.AddRange(CheckDataRaw);

            // Next we want to generate the non-check/item data
            // OBSOLETE - Will be replaced with new code
            /*List<byte> dataBytes = GenerateEntranceTable();
            if (dataBytes != null)
            {
                SeedHeaderRaw.shuffledEntranceInfoDataOffset = (UInt16)GCIDataRaw.Count();
                GCIDataRaw.AddRange(dataBytes);
            }*/

            //// OBSOLETE - Will be replaced with new code
            /*dataBytes = GenerateBgmData();
            if (dataBytes != null)
            {
                SeedHeaderRaw.bgmInfoDataOffset = (UInt16)GCIDataRaw.Count();
                GCIDataRaw.AddRange(dataBytes);
            }

            dataBytes = GenerateFanfareData();
            if (dataBytes != null)
            {
                SeedHeaderRaw.fanfareInfoDataOffset = (UInt16)GCIDataRaw.Count();
                GCIDataRaw.AddRange(dataBytes);
            }

            dataBytes = GenerateSfxData();
            if (dataBytes != null)
            {
                SeedHeaderRaw.sfxInfoDataOffset = (UInt16)GCIDataRaw.Count();
                GCIDataRaw.AddRange(dataBytes);
            }*/

            List<byte> dataBytes = GenerateReturnPlaceSection();
            if (dataBytes != null)
            {
                SeedHeaderRaw.returnPlaceSectionOffset = (UInt16)GCIDataRaw.Count();
                GCIDataRaw.AddRange(dataBytes);
            }

            SeedHeaderRaw.totalSize = (uint)(
                SeedHeaderSize
                + GCIDataRaw.Count
            );

            // Generate Seed Data
            currentSeedHeader.AddRange(GenerateSeedHeader());
            currentSeedData.AddRange(currentSeedHeader);
            currentSeedData.AddRange(GCIDataRaw);

            return currentSeedData.ToArray();
        }

        private List<byte> GenerateSeedHeader()
        {
            List<byte> seedHeader = new();
            SharedSettings randomizerSettings = Randomizer.SSettings;
            seedHeader.AddRange(Converter.StringBytes("TPR")); // magic
            seedHeader.AddRange(Converter.StringBytes(seedGenResults.playthroughName, 33)); // seed name
            SeedHeaderRaw.headerSize = (ushort)SeedHeaderSize;
            SeedHeaderRaw.dataSize = (ushort)GCIDataRaw.Count;
            // total size

            int donationValue = randomizerSettings.affordableDonations
                ? Math.Max(randomizerSettings.maloShopDonation, 1900)
                : 2000 - randomizerSettings.maloShopDonation;
            SeedHeaderRaw.maloShopDonationAmount = (ushort)donationValue;
            SeedHeaderRaw.castleRequirements = (byte)randomizerSettings.castleRequirements;
            SeedHeaderRaw.palaceRequirements = (byte)randomizerSettings.palaceRequirements;
            byte mapBits = 0;
            bool[] mapFlags = new bool[]
            {
                false,
                randomizerSettings.skipSnowpeakEntrance,
                randomizerSettings.openMap,
                randomizerSettings.lanayruTwilightCleared,
                randomizerSettings.eldinTwilightCleared,
                randomizerSettings.faronTwilightCleared,
                randomizerSettings.skipPrologue,
                false,
            };
            for (int i = 0; i < mapFlags.GetLength(0); i++)
            {
                if (mapFlags[i])
                {
                    mapBits |= (byte)(0x80 >> i);
                }
            }

            SeedHeaderRaw.mapClearBits = mapBits;

            switch (randomizerSettings.damageMagnification)
            {
                case SSettings.Enums.DamageMagnification.OHKO:
                {
                    SeedHeaderRaw.damageMagnification = 80; // In a OHKO situation, we will need to deal a maximum magnification of 80 to ensure Link dies if the original damage was 1/4 heart.
                    break;
                }
                default:
                {
                    SeedHeaderRaw.damageMagnification = (byte)randomizerSettings.damageMagnification;
                    break;
                }
            }

            SeedHeaderRaw.totSwordRequirement = (byte)ItemFunctions.ToTSwordRequirements[(int)randomizerSettings.totEntrance];

            SeedHeaderRaw.mirrorChamberEntrance = (byte)randomizerSettings.mirrorChamberEntrance;

            if (randomizerSettings.castleRequirements == CastleRequirements.Hearts)
            {
                SeedHeaderRaw.barrierReqCount = (byte)(randomizerSettings.castleRequirementCount * 5);
            }
            else
            {
                SeedHeaderRaw.barrierReqCount = (byte)randomizerSettings.castleRequirementCount;
            }

            SeedHeaderRaw.hcBkRequirment = (byte)randomizerSettings.castleBKRequirements;
            if (randomizerSettings.castleBKRequirements == CastleBKRequirements.Hearts)
            {
                SeedHeaderRaw.hcBkReqCount = (byte)(randomizerSettings.castleBKRequirementCount * 5);
            }
            else
            {
                SeedHeaderRaw.hcBkReqCount = (byte)randomizerSettings.castleBKRequirementCount;
            }

            SeedHeaderRaw.triforcePieceReqCount = 0;
            SeedHeaderRaw.smallWalletMax = 69; // nice
            SeedHeaderRaw.bigWalletMax = 369;
            SeedHeaderRaw.giantWalletMax = 1234;
            SeedHeaderRaw.padding2 = 0;

            int[] glowAnyWorldInactive = MidnaGlowToInts(fcSettings.midnaHairGlowAnyWorldInactive);
            int[] glowLightWorldActive = MidnaGlowToInts(fcSettings.midnaHairGlowLightWorldActive);
            int[] glowDarkWorldActive = MidnaGlowToInts(fcSettings.midnaHairGlowDarkWorldActive);

            

            SeedHeaderRaw.l_normalColorA = glowAnyWorldInactive[0];
            SeedHeaderRaw.l_normalColorB = glowAnyWorldInactive[1];
            SeedHeaderRaw.l_lNormalKColor = fcSettings.midnaHairBaseDarkWorldInactive << 8;
            SeedHeaderRaw.l_lNormalKColor2 = fcSettings.midnaHairTipsDarkWorldAnyActive << 8;
            SeedHeaderRaw.l_bigColorA = glowDarkWorldActive[0];
            SeedHeaderRaw.l_bigColorB = glowDarkWorldActive[1];
            SeedHeaderRaw.l_bigKColor = fcSettings.midnaHairBaseAnyWorldActive << 8;
            SeedHeaderRaw.l_lNormalKColor = fcSettings.midnaHairBaseLightWorldInactive << 8;
            SeedHeaderRaw.l_lNormalKColor2 = fcSettings.midnaHairTipsLightWorldInactive << 8;
            SeedHeaderRaw.l_lBigColorA = glowLightWorldActive[0];
            SeedHeaderRaw.l_lBigColorB = glowLightWorldActive[0];
            SeedHeaderRaw.l_lBigKColor2 = fcSettings.midnaHairTipsLightWorldActive << 8;
            SeedHeaderRaw.wolfDomeAttackWave1Color = fcSettings.midnaDomeRingColor.getResult().basicDataEntry;
            SeedHeaderRaw.wolfDomeAttackWave2Color = fcSettings.midnaDomeRingColor.getResult().basicDataEntry;
            SeedHeaderRaw.lightSwordGlowColor = fcSettings.lightSwordGlowColor.getResult().basicDataEntry;
            SeedHeaderRaw.lanternColor = fcSettings.lanternGlowColor.getResult().basicDataEntry;
            SeedHeaderRaw.spawnInfo = ((int)0x2B << 24) | ((int)0x01 << 16) | ((int)0x01 << 8) | (int)0xFF; // vanilla spawn
            // Shop item info already set
            // return place section offset already set
            SeedHeaderRaw.trillDonationGoal = 0; // not implemented on frontend yet
            SeedHeaderRaw.customGoalValue = 0; // not implemented on frontend yet
            SeedHeaderRaw.paddinga9 = 0;
            SeedHeaderRaw.paddingab = 0;
            SeedHeaderRaw.aButtonColor = fcSettings.aBtnColor.getResult().basicDataEntry;
            SeedHeaderRaw.bButtonColor = fcSettings.bBtnColor.getResult().basicDataEntry;
            SeedHeaderRaw.xButtonColor = fcSettings.xBtnColor.getResult().basicDataEntry;
            SeedHeaderRaw.yButtonColor = fcSettings.yBtnColor.getResult().basicDataEntry;
            SeedHeaderRaw.zButtonColor = fcSettings.zBtnColor.getResult().basicDataEntry;
            SeedHeaderRaw.heartColor = fcSettings.heartColor.getResult().basicDataEntry;

            

            PropertyInfo[] seedHeaderProperties = SeedHeaderRaw.GetType().GetProperties();
            foreach (PropertyInfo headerObject in seedHeaderProperties)
            {
                if (headerObject.PropertyType == typeof(UInt32))
                {
                    seedHeader.AddRange(
                        Converter.GcBytes((UInt32)headerObject.GetValue(SeedHeaderRaw, null))
                    );
                }
                else if (headerObject.PropertyType == typeof(UInt64))
                {
                    seedHeader.AddRange(
                        Converter.GcBytes((UInt64)headerObject.GetValue(SeedHeaderRaw, null))
                    );
                }
                else if (headerObject.PropertyType == typeof(UInt16))
                {
                    seedHeader.AddRange(
                        Converter.GcBytes((UInt16)headerObject.GetValue(SeedHeaderRaw, null))
                    );
                }
                else if (headerObject.PropertyType == typeof(List<byte>))
                {
                    seedHeader.AddRange((List<byte>)headerObject.GetValue(SeedHeaderRaw, null));
                }
                else if (headerObject.PropertyType == typeof(byte))
                {
                    seedHeader.Add(Converter.GcByte((byte)headerObject.GetValue(SeedHeaderRaw, null)));
                }
            }

            while (seedHeader.Count < SeedHeaderSize)
            {
                seedHeader.Add((byte)0x0);
            }

            return seedHeader;
        }

        private List<byte> GeneratePatchSettings()
        {
            SharedSettings randomizerSettings = Randomizer.SSettings;
            List<byte> listOfPatches = new();

            bool[] flagsBitfieldArray =
            {
                randomizerSettings.transformAnywhere,
                randomizerSettings.quickTransform,
                randomizerSettings.increaseSpinnerSpeed,
                randomizerSettings.bonksDoDamage,
                randomizerSettings.autoFillWallet,
                randomizerSettings.modifyShopModels,
                fcSettings.lanternGlowColor.getResult().basicDataEntry == 0xFFFFFE, // Rainbow Lantern
                fcSettings.midnaHairBaseLightWorldInactive == 0xFFFFFE, // Rainbow Midna Hair
                fcSettings.lightSwordGlowColor.getResult().basicDataEntry == 0xFFFFFE, // Rainbow Light Sword
                fcSettings.lightSwordAlwaysGlows,
                fcSettings.midnaDomeRingColor.getResult().basicDataEntry == 0xFFFFFE, // Rainbow
                randomizerSettings.returnMoneyToChest,
                randomizerSettings.skipMinorCutscenes,
                randomizerSettings.openMap,
                randomizerSettings.fastIronBoots,
                fcSettings.disableEnemyBgm,
                randomizerSettings.instantText,
                randomizerSettings.skipMajorCutscenes,
                fcSettings.invertCameraAxis,
                randomizerSettings.warpWithoutTransform,
                randomizerSettings.fastBossDeaths,
                randomizerSettings.shuffleExteriorEntrances,
            };

            List<bool[]> flagArrayList = new() { flagsBitfieldArray };

            SeedHeaderRaw.flagBitfieldInfoNumEntries = (ushort)flagsBitfieldArray.Length;
            ushort dataOffset = (ushort)CheckDataRaw.Count;
            SeedHeaderRaw.flagBitfieldInfoDataOffset = (ushort)(dataOffset);

            foreach (bool[] flagArr in flagArrayList)
            {
                List<byte> listOfFlags = new() { 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }; // Align to 16 bytes
                int bitwiseOperator = 7;
                for (int i = 0, j = 0; i < flagArr.Length; i++)
                {
                    if (((i % 8) == 0) && (i >= 8))
                    {
                        bitwiseOperator = 7;
                        j++;
                    }

                    if (flagArr[i])
                    {
                        listOfFlags[j] |= Converter.GcByte(0x80 >> bitwiseOperator);
                    }

                    bitwiseOperator--;
                }
                // Next we reverse the list to account for the enum structure on the rando side
                listOfFlags = BackendFunctions.ReverseBytes(listOfFlags, 0x4);
                listOfPatches.AddRange(listOfFlags);
            }

            return listOfPatches;
        }

        private List<byte> ParsePOEReplacements()
        {
            List<byte> listOfPOEReplacements = new();
            ushort count = 0;
            foreach (KeyValuePair<string, Check> checkList in Randomizer.Checks.CheckDict.ToList())
            {
                Check currentCheck = checkList.Value;
                if (currentCheck.dataCategory.Contains("Poe"))
                {
                    listOfPOEReplacements.Add(Converter.GcByte(currentCheck.stageIDX[0]));
                    listOfPOEReplacements.Add(
                        Converter.GcByte(
                            byte.Parse(
                                currentCheck.flag,
                                System.Globalization.NumberStyles.HexNumber
                            )
                        )
                    );
                    listOfPOEReplacements.Add(Converter.GcByte((int)currentCheck.itemId));
                    listOfPOEReplacements.Add(Converter.GcByte(0x0)); // padding
                    count++;
                }
            }

            SeedHeaderRaw.poeCheckInfoNumEntries = count;
            SeedHeaderRaw.poeCheckInfoDataOffset = (ushort)(CheckDataRaw.Count);
            return listOfPOEReplacements;
        }

        private List<byte> ParseBossReplacements()
        {
            List<byte> listOfBossReplacements = new();
            ushort count = 0;
            foreach (KeyValuePair<string, Check> checkList in Randomizer.Checks.CheckDict.ToList())
            {
                Check currentCheck = checkList.Value;
                if (currentCheck.dataCategory.Contains("Boss"))
                {
                    listOfBossReplacements.AddRange(
                        Converter.GcBytes((UInt16)currentCheck.stageIDX[0])
                    );
                    listOfBossReplacements.Add(Converter.GcByte((int)currentCheck.itemId));
                    listOfBossReplacements.Add(Converter.GcByte(0x0)); // padding
                    count++;
                }
            }

            SeedHeaderRaw.bossCheckInfoNumEntries = count;
            SeedHeaderRaw.bossCheckInfoDataOffset = (ushort)(CheckDataRaw.Count);
            return listOfBossReplacements;
        }

        private List<KeyValuePair<int, int>> BuildMidnaHairBytes()
        {
            int[] glowAnyWorldInactive = MidnaGlowToInts(fcSettings.midnaHairGlowAnyWorldInactive);
            int[] glowLightWorldActive = MidnaGlowToInts(fcSettings.midnaHairGlowLightWorldActive);
            int[] glowDarkWorldActive = MidnaGlowToInts(fcSettings.midnaHairGlowDarkWorldActive);

            return new()
            {
                new(0xA41C, glowAnyWorldInactive[0]),
                new(0xA420, glowAnyWorldInactive[1]),
                new(0xA424, fcSettings.midnaHairBaseDarkWorldInactive << 8),
                new(0xA428, fcSettings.midnaHairTipsDarkWorldAnyActive << 8),
                new(0xA42C, glowDarkWorldActive[0]),
                new(0xA430, glowDarkWorldActive[1]),
                new(0xA434, fcSettings.midnaHairBaseAnyWorldActive << 8),
                new(0xA438, fcSettings.midnaHairBaseLightWorldInactive << 8),
                new(0xA43C, fcSettings.midnaHairTipsLightWorldInactive << 8),
                new(0xA440, glowLightWorldActive[0]),
                new(0xA444, glowLightWorldActive[1]),
                new(0xA448, fcSettings.midnaHairTipsLightWorldActive << 8),
            };
        }

        private int[] MidnaGlowToInts(int glowRgb)
        {
            // returns 00RR00GG 00BB0000
            int[] ret = { (glowRgb & 0xFF0000) | (glowRgb & 0xFF00) >> 8, (glowRgb & 0xFF) << 16 };
            return ret;
        }

        private List<byte> ParseShopItems()
        {
            List<byte> listOfShopItems = new();
            ushort count = 0;
            foreach (KeyValuePair<string, Check> checkList in Randomizer.Checks.CheckDict.ToList())
            {
                Check currentCheck = checkList.Value;
                if (currentCheck.dataCategory.Contains("Shop"))
                {
                    listOfShopItems.Add(
                        Converter.GcByte(
                            int.Parse(
                                currentCheck.flag,
                                System.Globalization.NumberStyles.HexNumber
                            )
                        )
                    );
                    listOfShopItems.Add(Converter.GcByte((int)currentCheck.itemId));
                    listOfShopItems.Add(Converter.GcByte(0x0)); // padding
                    listOfShopItems.Add(Converter.GcByte(0x0)); // padding
                    count++;
                }
            }

            SeedHeaderRaw.shopItemInfoNumEntries = count;
            SeedHeaderRaw.shopItemInfoDataOffset = (ushort)(CheckDataRaw.Count);
            return listOfShopItems;
        }

        private List<byte> ParseEventItems()
        {
            List<byte> listOfEventItems = new();
            ushort count = 0;
            foreach (KeyValuePair<string, Check> checkList in Randomizer.Checks.CheckDict.ToList())
            {
                Check currentCheck = checkList.Value;
                if (currentCheck.dataCategory.Contains("Event"))
                {
                    // Handle each event check type since we don't want to place anything unless the check is shuffled
                    if (
                        currentCheck.checkCategory.Contains("Fish Journal")
                        && !Randomizer.SSettings.shuffleFishJournals
                    )
                    {
                        continue;
                    }
                    if (
                        currentCheck.checkCategory.Contains("Legendary Loach")
                        && !Randomizer.SSettings.shuffleLegendaryLoach
                    )
                    {
                        continue;
                    }

                    if (
                        currentCheck.checkCategory.Contains("Animal Conversation")
                        && !Randomizer.SSettings.shuffleAnimalConversations
                    )
                    {
                        continue;
                    }

                    if (
                        currentCheck.checkCategory.Contains("Minigame")
                        && !Randomizer.SSettings.shuffleMinigames
                    )
                    {
                        continue;
                    }
                    listOfEventItems.Add(Converter.GcByte((byte)currentCheck.itemId));

                    listOfEventItems.Add(Converter.GcByte((byte)currentCheck.stageIDX[0]));

                    listOfEventItems.Add(Converter.GcByte((byte)currentCheck.roomIDX));
                    listOfEventItems.Add(
                        Converter.GcByte(
                            byte.Parse(
                                currentCheck.flag,
                                System.Globalization.NumberStyles.HexNumber
                            )
                        )
                    );
                    count++;
                }
            }

            SeedHeaderRaw.eventCheckInfoNumEntries = count;
            SeedHeaderRaw.eventCheckInfoDataOffset = (ushort)(CheckDataRaw.Count);
            return listOfEventItems;
        }

        private List<byte> ParseFlagItems()
        {
            List<byte> listOfFlagItems = new();
            ushort count = 0;
            foreach (KeyValuePair<string, Check> checkList in Randomizer.Checks.CheckDict.ToList())
            {
                Check currentCheck = checkList.Value;
                if (currentCheck.dataCategory.Contains("Flag"))
                {
                    listOfFlagItems.AddRange(
                        Converter.GcBytes(
                            UInt16.Parse(
                                currentCheck.flag,
                                System.Globalization.NumberStyles.HexNumber
                            )
                        )
                    );

                    listOfFlagItems.Add(Converter.GcByte((byte)currentCheck.stageIDX[0]));

                    listOfFlagItems.Add(Converter.GcByte((byte)currentCheck.itemId));
                    listOfFlagItems.Add(Converter.GcByte(0xFF));
                    count++;
                }
            }

            SeedHeaderRaw.flagCheckInfoNumEntries = count;
            SeedHeaderRaw.flagCheckInfoDataOffset = (ushort)(CheckDataRaw.Count);
            return listOfFlagItems;
        }

        private List<byte> ParseStartingItems()
        {
            SharedSettings randomizerSettings = Randomizer.SSettings;
            List<byte> listOfStartingItems = new();
            ushort count = 0;
            if (randomizerSettings.ftSmallKeySettings == SmallKeySettings.Keysy)
            {
                randomizerSettings.startingItems.RemoveAll(Item =>
                    Item == Item.Forest_Temple_Small_Key
                );
            }

            if (randomizerSettings.gmSmallKeySettings == SmallKeySettings.Keysy)
            {
                randomizerSettings.startingItems.RemoveAll(Item =>
                    Item == Item.Goron_Mines_Small_Key
                );
            }

            if (randomizerSettings.lbtSmallKeySettings == SmallKeySettings.Keysy)
            {
                randomizerSettings.startingItems.RemoveAll(Item =>
                    Item == Item.Lakebed_Temple_Small_Key
                );
            }

            if (randomizerSettings.agSmallKeySettings == SmallKeySettings.Keysy)
            {
                randomizerSettings.startingItems.RemoveAll(Item =>
                    Item == Item.Arbiters_Grounds_Small_Key
                );
            }
            if (randomizerSettings.sprSmallKeySettings == SmallKeySettings.Keysy)
            {
                randomizerSettings.startingItems.RemoveAll(Item =>
                    Item == Item.Snowpeak_Ruins_Small_Key
                );
                randomizerSettings.startingItems.Remove(Item.Snowpeak_Ruins_Ordon_Goat_Cheese);
                randomizerSettings.startingItems.Remove(Item.Snowpeak_Ruins_Ordon_Pumpkin);
            }
            if (randomizerSettings.totSmallKeySettings == SmallKeySettings.Keysy)
            {
                randomizerSettings.startingItems.RemoveAll(Item =>
                    Item == Item.Temple_of_Time_Small_Key
                );
            }
            if (randomizerSettings.citsSmallKeySettings == SmallKeySettings.Keysy)
            {
                randomizerSettings.startingItems.RemoveAll(Item =>
                    Item == Item.City_in_The_Sky_Small_Key
                );
            }
            if (randomizerSettings.potSmallKeySettings == SmallKeySettings.Keysy)
            {
                randomizerSettings.startingItems.RemoveAll(Item =>
                    Item == Item.Palace_of_Twilight_Small_Key
                );
            }
            if (randomizerSettings.hcSmallKeySettings == SmallKeySettings.Keysy)
            {
                randomizerSettings.startingItems.RemoveAll(Item =>
                    Item == Item.Hyrule_Castle_Small_Key
                );
            }

            foreach (Item startingItem in randomizerSettings.startingItems)
            {
                listOfStartingItems.Add(Converter.GcByte((int)startingItem));
                count++;
            }

            SeedHeaderRaw.startingItemInfoNumEntries = count;
            SeedHeaderRaw.startingItemInfoDataOffset = (ushort)(CheckDataRaw.Count);
            return listOfStartingItems;
        }

        private List<byte> GenerateEventFlags()
        {
            List<byte> listOfEventFlags = new();
            ushort count = 0;
            byte[,] arrayOfEventFlags = { };

            if (!Randomizer.SSettings.skipBridgeDonation)
            {
                byte[,] donationBits = Randomizer.SSettings.affordableDonations
                    ? new byte[,]
                    {
                        { 0xF9, 0x3 }, // Add 900 rupees to Malo Mart
                        { 0xFA, 0x84 },
                    }
                    : new byte[,]
                    {
                        { 0xF9, 0x1 }, // Add 256 Rupees to Malo Mart.
                        { 0xFA, 0xF4 }, // Add 244 Rupees to Malo Mart.
                    };
                arrayOfEventFlags = BackendFunctions.ConcatFlagArrays(
                    arrayOfEventFlags,
                    donationBits
                );
            }

            byte[,] charloDonationBits = Randomizer.SSettings.affordableDonations
                ? new byte[,]
                {
                    { 0xF7, 0x3 }, // Add 900 rupees to Charlo
                    { 0xF8, 0x84 },
                }
                : new byte[,]
                {
                    { 0xF7, 0x1 }, // Add 256 Rupees to Charlo
                    { 0xF8, 0xF4 }, // Add 244 Rupees to Charlo
                };

            arrayOfEventFlags = BackendFunctions.ConcatFlagArrays(
                arrayOfEventFlags,
                charloDonationBits
            );

            arrayOfEventFlags = BackendFunctions.ConcatFlagArrays(
                arrayOfEventFlags,
                Assets.Flags.BaseRandomizerEventFlags
            );

            foreach (KeyValuePair<int, byte[,]> flagSettingsPair in Assets.Flags.EventFlags)
            {
                if (Flags.FlagSettings[flagSettingsPair.Key])
                {
                    arrayOfEventFlags = BackendFunctions.ConcatFlagArrays(
                        arrayOfEventFlags,
                        flagSettingsPair.Value
                    );
                }
            }

            for (int i = 0; i < arrayOfEventFlags.GetLength(0); i++)
            {
                listOfEventFlags.Add(Converter.GcByte(arrayOfEventFlags[i, 0]));
                listOfEventFlags.Add(Converter.GcByte(arrayOfEventFlags[i, 1]));
                count++;
            }

            SeedHeaderRaw.eventFlagsInfoNumEntries = count;
            SeedHeaderRaw.eventFlagsInfoDataOffset = (ushort)(CheckDataRaw.Count);
            return listOfEventFlags;
        }

        private List<byte> GenerateRegionFlags()
        {
            List<byte> listOfRegionFlags = new();
            ushort count = 0;
            byte[,] arrayOfRegionFlags = { };

            arrayOfRegionFlags = BackendFunctions.ConcatFlagArrays(
                arrayOfRegionFlags,
                Assets.Flags.BaseRandomizerRegionFlags
            );

            foreach (KeyValuePair<int, byte[,]> flagSettingsPair in Assets.Flags.RegionFlags)
            {
                if (Flags.FlagSettings[flagSettingsPair.Key])
                {
                    arrayOfRegionFlags = BackendFunctions.ConcatFlagArrays(
                        arrayOfRegionFlags,
                        flagSettingsPair.Value
                    );
                }
            }

            for (int i = 0; i < arrayOfRegionFlags.GetLength(0); i++)
            {
                listOfRegionFlags.Add(Converter.GcByte(arrayOfRegionFlags[i, 0]));
                listOfRegionFlags.Add(Converter.GcByte(arrayOfRegionFlags[i, 1]));
                count++;
            }

            SeedHeaderRaw.regionFlagsInfoNumEntries = count;
            SeedHeaderRaw.regionFlagsInfoDataOffset = (ushort)(CheckDataRaw.Count);
            return listOfRegionFlags;
        }

       /* private List<byte> GenerateEntranceTable()
        {
            //Console.WriteLine(seedGenResults.entrances);
            List<byte> entranceTable = new();
            string[] entranceBytes = seedGenResults.entrances.Split(",");
            for (int i = 0; i < entranceBytes.Count() - 1; i++)
            {
                //Console.WriteLine("Start: " + entranceBytes[i]);
                entranceTable.Add(
                    Converter.GcByte(
                        byte.Parse(entranceBytes[i], System.Globalization.NumberStyles.HexNumber)
                    )
                );
                i++;
                entranceTable.Add(
                    Converter.GcByte(
                        byte.Parse(entranceBytes[i], System.Globalization.NumberStyles.HexNumber)
                    )
                );
                i++;
                entranceTable.Add(
                    Converter.GcByte(
                        byte.Parse(entranceBytes[i], System.Globalization.NumberStyles.HexNumber)
                    )
                );
                i++;
                entranceTable.Add(
                    Converter.GcByte(
                        byte.Parse(entranceBytes[i], System.Globalization.NumberStyles.HexNumber)
                    )
                );
                i++;
                entranceTable.Add(
                    Converter.GcByte(
                        byte.Parse(entranceBytes[i], System.Globalization.NumberStyles.HexNumber)
                    )
                );
                i++;
                entranceTable.Add(
                    Converter.GcByte(
                        byte.Parse(entranceBytes[i], System.Globalization.NumberStyles.HexNumber)
                    )
                );
                i++;
                entranceTable.Add(
                    Converter.GcByte(
                        byte.Parse(entranceBytes[i], System.Globalization.NumberStyles.HexNumber)
                    )
                );
                i++;
                entranceTable.Add(
                    Converter.GcByte(
                        byte.Parse(entranceBytes[i], System.Globalization.NumberStyles.HexNumber)
                    )
                );
                SeedHeaderRaw.shuffledEntranceInfoNumEntries++;
            }
            return entranceTable;
        }*/

        private List<byte> GenerateReturnPlaceSection()
        {
            int headerSize = 0xA;
            List<byte> finalResult = new();
            List<byte> data = new();
            List<byte> compTable = new();
            List<uint> returnPlaceTable = new();
            Dictionary<uint, int> returnPlaceValToResultIndex = new();

            ReturnPlace ftRetPl = new(StageIDs.Forest_Temple, 0x16, 0, -1);
            ReturnPlace gmRetPl = new(StageIDs.Goron_Mines, 0x1, 0, -1);
            ReturnPlace lbtRetPl = new(StageIDs.Lakebed_Temple, 0, 0, -1);
            ReturnPlace agRetPl = new(StageIDs.Arbiters_Grounds, 0, 0, -1);
            ReturnPlace sprRetPl = new(StageIDs.Snowpeak_Ruins, 0, 0, -1);
            ReturnPlace totRetPl = new(StageIDs.Temple_of_Time, 0, 0, -1);
            ReturnPlace citsRetPl = new(StageIDs.City_in_the_Sky, 0, 3, -1);
            ReturnPlace potRetPl = new(StageIDs.Palace_of_Twilight, 0, 0, -1);
            ReturnPlace hcRetPl = new(StageIDs.Hyrule_Castle, 0xB, 0, -1);

            // Note: need to include the connected dungeon (if it exists) for (mini)bosses so that
            // Midna can check that mapping to see if canReturnToDungeonEntrance.

            List<(ReturnPlaceComparison, ReturnPlace)> list = new()
            {
                // --- Crashes/softlocks/jank ---
                // Check not starting goats minigame to avoid softlock.
                (new(StageIDs.Ordon_Ranch, -1, 3, 4), null),
                // Check not starting Plumm minigame to avoid loading in on the OoB ledge.
                (new(StageIDs.Zoras_River, -1, 0, 4), null),
                // Check not loading into Iza room after defeating shadow beasts to avoid some jank.
                (new(StageIDs.Zoras_River, 1, 2, 0), null),
                // Check not entering on canoe to avoid jank when S+Q and retry back to top. Instead
                // you can S+Q back to top with in a more convenient and less jank way.
                (new(StageIDs.Lake_Hylia, -1, 2, -1), null),
                // --- Adjustments for Entrance Rando ---
                // Check not canoe fishing to avoid unearned Fishing Hole access for interiors ER.
                (new(StageIDs.Fishing_Pond, -1, 4, -1), null),
                // For CoO, always send back to the top on the inside.
                (
                    new(StageIDs.Cave_of_Ordeals, -1, -1, -1),
                    new(StageIDs.Cave_of_Ordeals, 0, 0, -1)
                ),
                // --- Portal handling ---
                // Change back to vanilla values since point -4 is not valid for loading a save.
                (new(StageIDs.Death_Mountain, 3, -4, -1), new(StageIDs.Death_Mountain, 3, 5, -1)),
                (new(StageIDs.Faron_Woods, 0, -4, -1), new(StageIDs.Faron_Woods, 0, 0, -1)), // S FW
                (new(StageIDs.Faron_Woods, 6, -4, -1), new(StageIDs.Faron_Woods, 6, 0xFE, -1)), // N FW
                (new(StageIDs.Gerudo_Desert, 0, -4, -1), new(StageIDs.Gerudo_Desert, 0, 0xB, -1)),
                (new(StageIDs.Hyrule_Field, 0, -4, -1), new(StageIDs.Hyrule_Field, 0, 0xF, -1)), // Bridge of Eldin
                (new(StageIDs.Hyrule_Field, 3, -4, -1), new(StageIDs.Hyrule_Field, 3, 6, -1)), // KG
                (
                    new(StageIDs.Kakariko_Village, 0, -4, -1),
                    new(StageIDs.Kakariko_Village, 0, 5, -1)
                ),
                (new(StageIDs.Lake_Hylia, 0, -4, -1), new(StageIDs.Lake_Hylia, 0, 0x85, -1)),
                // Reposition Mirror Chamber point to one without save prompt to avoid jank / ER impacts.
                (new(StageIDs.Mirror_Chamber, 4, -4, -1), new(StageIDs.Mirror_Chamber, 4, 2, -1)),
                (new(StageIDs.Ordon_Spring, 1, -4, -1), new(StageIDs.Ordon_Spring, 1, 0x1E, -1)),
                (
                    new(StageIDs.Outside_Castle_Town, 8, -4, -1),
                    new(StageIDs.Outside_Castle_Town, 8, 7, -1)
                ),
                (new(StageIDs.Sacred_Grove, 1, -4, -1), new(StageIDs.Sacred_Grove, 1, 0xFE, -1)),
                (new(StageIDs.Snowpeak, 1, -4, -1), new(StageIDs.Snowpeak, 1, 5, -1)),
                (
                    new(StageIDs.Upper_Zoras_River, 0, -4, -1),
                    new(StageIDs.Upper_Zoras_River, 0, 0x63, -1)
                ),
                (new(StageIDs.Zoras_Domain, 0, -4, -1), new(StageIDs.Zoras_Domain, 0, 0, -1)),
                // --- Dungeons --- This only includes the static ones. Boss rooms for FT through
                // PoT are handled below so they support dynamic dungeons based on boss rooms ER.
                // Minibosses are also handled below in case we ever add miniboss shuffle, though
                // currently they are always vanilla. Should already work for mixed pools as well.
                (new(StageIDs.Forest_Temple, -1, -1, -1), ftRetPl),
                (new(StageIDs.Goron_Mines, -1, -1, -1), gmRetPl),
                (new(StageIDs.Lakebed_Temple, -1, -1, -1), lbtRetPl),
                (new(StageIDs.Arbiters_Grounds, -1, -1, -1), agRetPl),
                (new(StageIDs.Snowpeak_Ruins, -1, -1, -1), sprRetPl),
                (new(StageIDs.Temple_of_Time, -1, -1, -1), totRetPl),
                (new(StageIDs.City_in_the_Sky, -1, -1, -1), citsRetPl),
                (new(StageIDs.Palace_of_Twilight, -1, -1, -1), potRetPl),
                (new(StageIDs.Hyrule_Castle, -1, -1, -1), hcRetPl),
                (new(StageIDs.Ganondorf_Castle, -1, -1, -1), hcRetPl),
                (new(StageIDs.Ganondorf_Field, -1, -1, -1), hcRetPl),
            };

            // Dynamically handle the connected dungeon (if able) for (mini)bosses. Minibosses
            // currently are never randomized, but this code should be 90+% of the way to handling
            // them (including Darkhammer) if we ever add that as a feature. Should in theory
            // already work for mixed pools and more crazy stuff as well.
            EntranceRando.DeserializeSpawnTable();

            Dictionary<string, StageIDs> vanillaSpawnToSourceDungeonStage = new();

            List<EntranceInfo> entranceInfos = new();
            foreach (SpawnTableEntry entry in Randomizer.EntranceRandomizer.SpawnTable)
            {
                if (entry.Type == "Boss Room Exit")
                    continue;

                if (entry.SourceRoomSpawn != null)
                    entranceInfos.Add(entry.SourceRoomSpawn);

                if (entry.TargetRoomSpawn != null)
                    entranceInfos.Add(entry.TargetRoomSpawn);
            }

            foreach (EntranceInfo entranceInfo in entranceInfos)
            {
                StageIDs? maybeStageId = getDungeonStageIdFromRoomName(entranceInfo.SourceRoom);
                if (maybeStageId != null)
                {
                    StageIDs stageId = (StageIDs)maybeStageId;
                    if (stageId != StageIDs.Hyrule_Castle)
                    {
                        // Key is 2 chars each of stg,room,point for a six-char string.
                        string key =
                            entranceInfo.Stage.ToString("X2")
                            + entranceInfo.Room.ToString("X2")
                            + padToTwoPlaces(entranceInfo.Spawn);
                        vanillaSpawnToSourceDungeonStage[key] = stageId;
                    }
                }
            }

            Dictionary<StageIDs, ReturnPlace> dungeonToVanillaRetPlace = new()
            {
                { StageIDs.Forest_Temple, ftRetPl },
                { StageIDs.Goron_Mines, gmRetPl },
                { StageIDs.Lakebed_Temple, lbtRetPl },
                { StageIDs.Arbiters_Grounds, agRetPl },
                { StageIDs.Snowpeak_Ruins, sprRetPl },
                { StageIDs.Temple_of_Time, totRetPl },
                { StageIDs.City_in_the_Sky, citsRetPl },
                { StageIDs.Palace_of_Twilight, potRetPl },
            };
            Dictionary<StageIDs, ReturnPlace> miniOrBossToVanillaRetPlace = new()
            {
                { StageIDs.Ook, ftRetPl },
                { StageIDs.Diababa, ftRetPl },
                { StageIDs.Dangoro, gmRetPl },
                { StageIDs.Fyrus, gmRetPl },
                { StageIDs.Deku_Toad, lbtRetPl },
                { StageIDs.Morpheel, lbtRetPl },
                { StageIDs.Death_Sword, agRetPl },
                { StageIDs.Stallord, agRetPl },
                { StageIDs.Darkhammer, sprRetPl },
                { StageIDs.Blizzeta, sprRetPl },
                { StageIDs.Darknut, totRetPl },
                { StageIDs.Armogohma, totRetPl },
                { StageIDs.Aeralfos, citsRetPl },
                { StageIDs.Argorok, citsRetPl },
                { StageIDs.Phantom_Zant_1, potRetPl },
                { StageIDs.Phantom_Zant_2, potRetPl },
                { StageIDs.Zant_Main_Room, potRetPl },
                // Note: we include Zant_Main_Room since that is what is randomized. Later in the
                // code when we add the mapping for this stage, we add one for Zant_Fight at the
                // same time.
            };

            Dictionary<StageIDs, HashSet<StageIDs>> miniOrBossToRandomizedSources = new(
                miniOrBossToVanillaRetPlace.Count
            );

            // Iterate over the randomized entrances as stored in the seedGenResults.
            string[] chunks = seedGenResults.entrances.Split(',');
            for (int i = 0; i + 7 < chunks.Length; i += 8)
            {
                StageIDs newTargetStg = (StageIDs)
                    Converter.GcByte(
                        byte.Parse(chunks[i + 4], System.Globalization.NumberStyles.HexNumber)
                    );

                // If new target stage is a (mini)boss, then we check if we are coming from a
                // dungeon based on the vanilla spawn we are replacing.
                if (miniOrBossToVanillaRetPlace.ContainsKey(newTargetStg))
                {
                    // Check if vanilla target indicates we are coming from a dungeon. Key is 2
                    // chars each of stg,room,point for a six-char string.
                    string key =
                        padToTwoPlaces(chunks[i])
                        + padToTwoPlaces(chunks[i + 1])
                        + padToTwoPlaces(chunks[i + 2]);

                    // Skip over remaps of "Mirror Chamber Lower -> AG Boss Room". For Closed, the
                    // exit is irrelevant. For Open, entering Stallord from the back (point 3) is
                    // always remapped entering from the front (point 0). You can always die in the
                    // Stallord boss room to gain access to the dungeon before the Stallord boss
                    // door then S+Q or returnToDungeonEntrance, so there is no reason to disallow
                    // this from the boss room. For Barrier, it is assumed to send you to a boss
                    // room which you first must access from the front, so there is no need to treat
                    // this as an equally valid entrance such that it is unclear which leading area
                    // is the true parent of the boss room.
                    if (key == "193203")
                        continue;

                    if (
                        vanillaSpawnToSourceDungeonStage.TryGetValue(
                            key,
                            out StageIDs sourceDungeonStageId
                        )
                    )
                    {
                        if (
                            !miniOrBossToRandomizedSources.TryGetValue(
                                newTargetStg,
                                out HashSet<StageIDs> sourceStageIds
                            )
                        )
                        {
                            sourceStageIds = new();
                            miniOrBossToRandomizedSources[newTargetStg] = sourceStageIds;
                        }
                        // Check value is not null (null meaning already has a non-dungeon leading there).
                        if (sourceStageIds != null)
                            sourceStageIds.Add(sourceDungeonStageId);
                    }
                    else
                    {
                        // If non-dungeon room leads to a (mini)boss room, then cannot "return
                        // to dungeon entrance" from there.
                        miniOrBossToRandomizedSources[newTargetStg] = null;
                    }
                }
            }

            // Add returnPlaces for (mini)bosses.
            foreach (KeyValuePair<StageIDs, ReturnPlace> pair in miniOrBossToVanillaRetPlace)
            {
                StageIDs miniOrBossStg = pair.Key;

                ReturnPlace returnPlace;
                if (
                    miniOrBossToRandomizedSources.TryGetValue(
                        miniOrBossStg,
                        out HashSet<StageIDs> randomizedSources
                    )
                )
                {
                    if (randomizedSources != null && randomizedSources.Count == 1)
                    {
                        // If only one dungeon source leading to the (mini)boss, use the ReturnPlace
                        // for that dungeon.
                        StageIDs dungeonStageId = randomizedSources.First();
                        if (
                            !dungeonToVanillaRetPlace.TryGetValue(
                                dungeonStageId,
                                out ReturnPlace newRetPlace
                            )
                        )
                            throw new Exception(
                                $"Failed to map dungeonStageId {dungeonStageId} to vanilla return place."
                            );
                        returnPlace = newRetPlace;
                    }
                    else
                    {
                        // Cannot "return to dungeon entrance".
                        returnPlace = null;
                    }
                }
                else
                {
                    // Use the vanilla ReturnPlace for the (mini)boss room.
                    returnPlace = pair.Value;
                }

                list.Add((new(miniOrBossStg, -1, -1, -1), returnPlace));
                // If adding mapping for Zant_Main_Room, then add the same one for Zant_Fight.
                if (miniOrBossStg == StageIDs.Zant_Main_Room)
                    list.Add((new(StageIDs.Zant_Fight, -1, -1, -1), returnPlace));
            }

            // Build binary table now that all returnPlace mappings are set up.
            foreach ((ReturnPlaceComparison, ReturnPlace) pair in list)
            {
                ReturnPlaceComparison comp = pair.Item1;
                ReturnPlace returnPlace = pair.Item2;

                uint returnPlaceU32;
                if (returnPlace != null)
                    returnPlaceU32 = returnPlace.asU32();
                else
                    returnPlaceU32 = 0xFFFFFFFF;

                if (!returnPlaceValToResultIndex.TryGetValue(returnPlaceU32, out int matchIndex))
                {
                    matchIndex = returnPlaceTable.Count;
                    returnPlaceTable.Add(returnPlaceU32);
                    returnPlaceValToResultIndex[returnPlaceU32] = matchIndex;
                }

                compTable.Add(Converter.GcByte((int)comp.stageIDX));
                compTable.Add(Converter.GcByte(comp.roomNo));
                compTable.Add(Converter.GcByte(comp.point));
                compTable.Add(Converter.GcByte(comp.layer));

                data.Add(Converter.GcByte(matchIndex));
            }

            while ((headerSize + data.Count) % 4 != 0)
                data.Add(0);

            // Build header
            finalResult.AddRange(Converter.GcBytes((ushort)list.Count)); // numComparisons
            finalResult.AddRange(Converter.GcBytes((ushort)headerSize)); // matchIndexTable offset
            finalResult.AddRange(Converter.GcBytes((ushort)(headerSize + data.Count))); // compTable offset

            data.AddRange(compTable);

            finalResult.AddRange(Converter.GcBytes((ushort)returnPlaceTable.Count));
            finalResult.AddRange(Converter.GcBytes((ushort)(headerSize + data.Count)));
            foreach (uint returnPlaceU32 in returnPlaceTable)
            {
                data.AddRange(Converter.GcBytes(returnPlaceU32));
            }

            finalResult.AddRange(data);

            return finalResult;
        }

        private StageIDs? getDungeonStageIdFromRoomName(string roomName)
        {
            if (roomName == null)
                return null;

            int spaceIndex = roomName.IndexOf(' ');
            string firstChunk = spaceIndex >= 0 ? roomName.Substring(0, spaceIndex) : roomName;

            switch (firstChunk)
            {
                case "FT":
                    return StageIDs.Forest_Temple;
                case "GM":
                    return StageIDs.Goron_Mines;
                case "LBT":
                    return StageIDs.Lakebed_Temple;
                case "AG":
                    return StageIDs.Arbiters_Grounds;
                case "SPR":
                    return StageIDs.Snowpeak_Ruins;
                case "ToT":
                    return StageIDs.Temple_of_Time;
                case "CitS":
                    return StageIDs.City_in_the_Sky;
                case "PoT":
                    return StageIDs.Palace_of_Twilight;
                case "HC":
                    return StageIDs.Hyrule_Castle;
            }
            return null;
        }

        private string padToTwoPlaces(string input)
        {
            if (StringUtils.isEmpty(input))
                return "00";
            if (input.Length >= 2)
                return input;
            int numZerosToAdd = 2 - input.Length;
            string leadingZeros = new('0', numZerosToAdd);
            return leadingZeros + input;
        }

        /*private static List<byte> ParseMessageIDTables(
            int currentLanguage,
            List<byte> currentMessageData,
            Dictionary<byte, List<CustomMessages.MessageEntry>> seedDictionary
        )
        {
            List<byte> listOfCustomMsgIDs = new();
            ushort count = 0;
            CustomMessageHeaderRaw.msgIdTableOffset = (ushort)(
                MessageHeaderSize + currentMessageData.Count
            );
            foreach (
                CustomMessages.MessageEntry messageEntry in seedDictionary
                    .ElementAt(currentLanguage)
                    .Value
            )
            {
                listOfCustomMsgIDs.Add(Converter.GcByte(messageEntry.stageIDX));
                listOfCustomMsgIDs.Add(Converter.GcByte(messageEntry.roomIDX));
                listOfCustomMsgIDs.AddRange(Converter.GcBytes((UInt16)messageEntry.messageID));
                count++;
            }
            CustomMessageHeaderRaw.totalEntries = count;
            return listOfCustomMsgIDs;
        }

        private static List<byte> ParseCustomMessageData(
            int currentLanguage,
            List<byte> currentMessageData,
            Dictionary<byte, List<CustomMessages.MessageEntry>> seedDictionary
        )
        {
            List<byte> listOfMsgOffsets = new();
            List<byte> listOfCustomMessages = new();

            foreach (
                CustomMessages.MessageEntry messageEntry in seedDictionary
                    .ElementAt(currentLanguage)
                    .Value
            )
            {
                listOfMsgOffsets.AddRange(Converter.GcBytes((UInt32)listOfCustomMessages.Count));
                listOfCustomMessages.AddRange(Converter.MessageStringBytes(messageEntry.message));
                listOfCustomMessages.Add(Converter.GcByte(0x0));
            }
            CustomMessageHeaderRaw.msgTableSize = (ushort)(listOfCustomMessages.Count);

            for (int i = 0; i < listOfCustomMessages.Count; i++)
            {
                listOfCustomMessages[i] ^= 0xFF;
            }

            List<byte> customMsgIDTables = new();
            customMsgIDTables.AddRange(
                ParseMessageIDTables(currentLanguage, currentMessageData, seedDictionary)
            );

            List<byte> customMessageData = new();
            customMessageData.AddRange(customMsgIDTables);
            customMessageData.AddRange(listOfMsgOffsets);
            customMessageData.AddRange(listOfCustomMessages);
            return customMessageData;
        }

        private static List<ARCReplacement> GenerateChestSizeReplacements()
        {
            List<ARCReplacement> chestReplacements = new();

            foreach (KeyValuePair<string, Check> checkEntry in Randomizer.Checks.CheckDict)
            {
                Check check = checkEntry.Value;

                if (!check.checkCategory.Contains("Chest") || !check.dataCategory.Contains("ARC"))
                {
                    continue;
                }

                if (
                    check.arcOffsets == null
                    || check.arcOffsets.Count == 0
                    || check.chestLowerNibble == null
                )
                {
                    continue;
                }
                Item item = check.itemId;

                byte chestSize = ItemFunctions.GetChestSizeForItem(item);

                for (int i = 0; i < check.arcOffsets.Count; i++)
                {
                    uint itemOffset = uint.Parse(
                        check.arcOffsets[i],
                        System.Globalization.NumberStyles.HexNumber
                    );
                    uint chestTypeOffset = itemOffset - 0x13;

                    byte lowerNibble = byte.Parse(
                        check.chestLowerNibble,
                        System.Globalization.NumberStyles.HexNumber
                    );

                    byte chestTypeByte = (byte)((chestSize << 4) | lowerNibble);

                    string replacementValue = "000000" + chestTypeByte.ToString("X2");

                    chestReplacements.Add(
                        new ARCReplacement(
                            chestTypeOffset.ToString("X"),
                            replacementValue,
                            (byte)FileDirectory.Room,
                            (byte)ReplacementType.SingleByte,
                            check.stageIDX[i],
                            check.roomIDX
                        )
                    );
                }
            }

            return chestReplacements;
        }*/

        //The Bgm Section will be laid out as follows: (BgmReplacementCount,
        //{bgmId,replacementId,replacementWave},{...},fanfareReplacementCount,fanfareId,replacementId,{...})
        /*private List<byte> GenerateBgmData()
        {
            List<byte> data = new();
            List<SoundAssets.bgmData> replacementPool = new();
            List<SoundAssets.bgmReplacement> bgmReplacementArray = new();
            if (fcSettings.randomizeBgm == RandomizeBgm.Off)
            {
                return data;
            }
            Dictionary<string, SoundAssets.bgmData> dataList = JsonConvert.DeserializeObject<
                Dictionary<string, SoundAssets.bgmData>
            >(File.ReadAllText(Global.CombineRootPath("./Assets/Sound/BackgroundMusic.jsonc")));
            if (fcSettings.randomizeBgm != RandomizeBgm.Off)
            {
                foreach (KeyValuePair<string, SoundAssets.bgmData> currentData in dataList)
                {
                    if (
                        fcSettings.randomizeBgm == RandomizeBgm.Overworld
                        && currentData.Value.sceneBgm == true
                    )
                    {
                        replacementPool.Add(currentData.Value);
                    }
                    if (
                        fcSettings.randomizeBgm == RandomizeBgm.Dungeon
                        && currentData.Value.dungeonBgm == true
                    )
                    {
                        replacementPool.Add(currentData.Value);
                    }
                    if (
                        fcSettings.randomizeBgm == RandomizeBgm.All
                        && (
                            currentData.Value.sceneBgm == true
                            || currentData.Value.bossBgm == true
                            || currentData.Value.minibossBgm == true
                            || currentData.Value.minigameBgm == true
                            || currentData.Value.eventBgm == true
                        )
                    )
                    {
                        replacementPool.Add(currentData.Value);
                    }
                }
                foreach (SoundAssets.bgmData currentData in replacementPool)
                {
                    SoundAssets.bgmReplacement replacement = new();
                    replacement.replacementBgmTrack = currentData.bgmID;
                    replacement.replacementBgmWave = currentData.bgmWave;
                    Random rnd = new();
                    while (true)
                    {
                        replacement.originalBgmTrack = replacementPool[
                            rnd.Next(replacementPool.Count)
                        ].bgmID;
                        bool foundSame = false;
                        foreach (
                            SoundAssets.bgmReplacement currentReplacement in bgmReplacementArray
                        )
                        {
                            if (currentReplacement.originalBgmTrack == replacement.originalBgmTrack)
                            {
                                foundSame = true;
                                break;
                            }
                        }
                        if (foundSame == false)
                        {
                            bool incompatible = false;
                            for (int i = 0; i < IncompatibleReplacements.GetLength(0); i++)
                            {
                                int original = IncompatibleReplacements[i, 0];
                                int replacementBgm = IncompatibleReplacements[i, 1];
                                if (original == replacement.originalBgmTrack)
                                {
                                    if (replacementBgm == replacement.replacementBgmTrack)
                                    {
                                        incompatible = true;
                                    }
                                }
                            }
                            if (!incompatible)
                            {
                                break;
                            }
                        }
                    }
                    bgmReplacementArray.Add(replacement);
                }
                if (replacementPool.Count != bgmReplacementArray.Count)
                {
                    Console.WriteLine(
                        "BGM Pool ("
                            + replacementPool.Count
                            + ") and Replacement ("
                            + bgmReplacementArray.Count
                            + ") have different lengths!"
                    );
                }
                foreach (SoundAssets.bgmReplacement currentReplacement in bgmReplacementArray)
                {
                    data.Add((byte)currentReplacement.originalBgmTrack);
                    data.Add((byte)currentReplacement.replacementBgmTrack);
                    data.Add((byte)currentReplacement.replacementBgmWave);
                    data.Add((byte)0x0); // Padding
                }
            }
            SeedHeaderRaw.bgmInfoNumEntries = (byte)bgmReplacementArray.Count;
            return data;
        }

        private List<byte> GenerateFanfareData()
        {
            List<byte> data = new();
            List<SoundAssets.bgmData> replacementPool = new();
            List<SoundAssets.bgmReplacement> fanfareReplacementArray = new();
            if (fcSettings.randomizeFanfares)
            {
                Dictionary<string, SoundAssets.bgmData> dataList = JsonConvert.DeserializeObject<
                    Dictionary<string, SoundAssets.bgmData>
                >(File.ReadAllText(Global.CombineRootPath("./Assets/Sound/BackgroundMusic.jsonc")));
                foreach (KeyValuePair<string, SoundAssets.bgmData> currentData in dataList)
                {
                    if (currentData.Value.isFanfare == true && currentData.Value.bgmWave == 0)
                    {
                        replacementPool.Add(currentData.Value);
                    }
                }
                foreach (SoundAssets.bgmData currentData in replacementPool)
                {
                    SoundAssets.bgmReplacement replacement = new();
                    replacement.replacementBgmTrack = currentData.bgmID;
                    replacement.replacementBgmWave = 0;
                    Random rnd = new();
                    while (true)
                    {
                        replacement.originalBgmTrack = replacementPool[
                            rnd.Next(replacementPool.Count)
                        ].bgmID;
                        bool foundSame = false;
                        foreach (
                            SoundAssets.bgmReplacement currentReplacement in fanfareReplacementArray
                        )
                        {
                            if (currentReplacement.originalBgmTrack == replacement.originalBgmTrack)
                            {
                                foundSame = true;
                                break;
                            }
                        }
                        if (foundSame == false)
                        {
                            break;
                        }
                    }
                    fanfareReplacementArray.Add(replacement);
                }
                if (replacementPool.Count != fanfareReplacementArray.Count)
                {
                    Console.WriteLine(
                        "Fanfare Pool ("
                            + replacementPool.Count
                            + ") and Replacement ("
                            + fanfareReplacementArray.Count
                            + ") have different lengths!"
                    );
                }
                foreach (SoundAssets.bgmReplacement currentReplacement in fanfareReplacementArray)
                {
                    data.Add((byte)currentReplacement.originalBgmTrack);
                    data.Add((byte)currentReplacement.replacementBgmTrack);
                    data.Add((byte)0x0); // Padding
                    data.Add((byte)0x0); // Padding
                }
            }
            SeedHeaderRaw.fanfareInfoNumEntries = (byte)fanfareReplacementArray.Count;

            return data;
        }

        private List<byte> GenerateSfxData()
        {
            List<byte> data = new();
            int replacementCount = 0;
            if (fcSettings.randomizeSfx)
            {
                List<List<SoundAssets.JAISoundID>> sfxLists = new()
                {
                    SoundAssets.itemSoundEffects,
                    SoundAssets.playerSoundEffects,
                    SoundAssets.gameSoundEffects,
                    SoundAssets.equipmentSoundEffects,
                };
                List<SoundAssets.JAISoundID> originalSfxList = new();
                List<SoundAssets.JAISoundID> replacementSfxList = new();

                foreach (List<SoundAssets.JAISoundID> sfxList in sfxLists)
                {
                    originalSfxList.AddRange(sfxList);
                }
                foreach (SoundAssets.JAISoundID sfx in originalSfxList)
                {
                    Random rnd = new();
                    while (true)
                    {
                        SoundAssets.JAISoundID replacement = originalSfxList[
                            rnd.Next(originalSfxList.Count)
                        ];
                        if (replacement != sfx)
                        {
                            replacementSfxList.Add(replacement);
                            break;
                        }
                    }
                }
                if (originalSfxList.Count != replacementSfxList.Count)
                {
                    Console.WriteLine(
                        "Sfx Pool ("
                            + originalSfxList.Count
                            + ") and Replacement ("
                            + replacementSfxList.Count
                            + ") have different lengths!"
                    );
                }

                for (int i = 0; i < originalSfxList.Count; i++)
                {
                    data.AddRange(Converter.GcBytes((UInt32)originalSfxList[i]));
                    data.AddRange(Converter.GcBytes((UInt32)replacementSfxList[i]));
                }
                replacementCount = replacementSfxList.Count;
            }
            SeedHeaderRaw.sfxInfoNumEntries = (byte)replacementCount;

            return data;
        }*/

        private static string getStartingTime()
        {
            string time = "203F"; // By default, starting time is in the evening
            switch (Randomizer.SSettings.startingToD)
            {
                case StartingToD.Morning:
                {
                    time = "700F"; // Set time to 105
                    break;
                }
                case StartingToD.Noon:
                {
                    time = "C00F"; // Set time to 180
                    break;
                }
                case StartingToD.Night:
                {
                    time = "000F"; // Set time to 0
                    break;
                }
            }
            return time;
        }

        private static readonly int[,] IncompatibleReplacements = new int[,]
        {
            //Original, Replacement
            { 62, 148 }, // Armogohma Phase 1 overwriting Palace Theme
            { 62, 98 }, // Zant Boss Theme overwriting Palace Theme
            { 44, 8 }, // Ook Battle Music overwriting House Interiors
            { 55, 8 }, // Ook Battle Music overwriting Snowpeak Ruins
        };

        private class SeedHeader
        {
            /* 0x24 */public UInt16 headerSize { get; set; } // Total size of the header in bytes

            /* 0x26 */public UInt16 dataSize { get; set; } // Total number of bytes in the check data

            /* 0x28 */public UInt32 totalSize { get; set; } // Total number of bytes in the gci after the comments

            /* 0x2C */public UInt16 flagBitfieldInfoNumEntries { get; set; } // bitArray where each bit represents a patch/modification to be applied for this playthrough

            /* 0x2E */public UInt16 flagBitfieldInfoDataOffset { get; set; }

            /* 0x30 */public UInt16 eventFlagsInfoNumEntries { get; set; } // eventFlags that need to be set for this seed

            /* 0x32 */public UInt16 eventFlagsInfoDataOffset { get; set; }

            /* 0x34 */public UInt16 regionFlagsInfoNumEntries { get; set; } // regionFlags that need to be set, alternating

            /* 0x36 */public UInt16 regionFlagsInfoDataOffset { get; set; }

            /* 0x38 */public UInt16 poeCheckInfoNumEntries { get; set; }

            /* 0x3A */public UInt16 poeCheckInfoDataOffset { get; set; }

            /* 0x3C */public UInt16 bossCheckInfoNumEntries { get; set; }

            /* 0x3E */public UInt16 bossCheckInfoDataOffset { get; set; }

            /* 0x40 */public UInt16 eventCheckInfoNumEntries { get; set; }

            /* 0x42 */public UInt16 eventCheckInfoDataOffset { get; set; }

            /* 0x44 */public UInt16 startingItemInfoNumEntries { get; set; }

            /* 0x46 */public UInt16 startingItemInfoDataOffset { get; set; }

            /* 0x48 */public UInt16 maloShopDonationAmount { get; set; }

            /* 0x4A */public byte castleRequirements { get; set; }

            /* 0x4B */public byte palaceRequirements { get; set; }

            /* 0x4C */public byte mapClearBits { get; set; }

            /* 0x4D */public byte damageMagnification { get; set; }

            /* 0x4E */public byte totSwordRequirement { get; set; }

            /* 0x4F */public byte mirrorChamberEntrance { get; set; }

            /* 0x50 */public byte barrierReqCount { get; set; }

            /* 0x51 */public byte hcBkRequirment { get; set; }

            /* 0x52 */public byte hcBkReqCount { get; set; }

            /* 0x53 */public byte triforcePieceReqCount { get; set; }

            /* 0x54 */public UInt16 smallWalletMax { get; set; }

            /* 0x56 */public UInt16 bigWalletMax { get; set; }

            /* 0x58 */public UInt16 giantWalletMax { get; set; }

            /* 0x5A */public UInt16 padding2 { get; set; }

            /* 0x5C */public Int32 l_normalColorA { get; set; }
            /* 0x60 */public Int32 l_normalColorB { get; set; }

            /* 0x64 */public Int32 l_normalKColor { get; set; }

            /* 0x68 */public Int32 l_normalKColor2 { get; set; }

            /* 0x6C */public Int32 l_bigColorA { get; set; }
            /* 0x70 */public Int32 l_bigColorB { get; set; }

            /* 0x74 */public Int32 l_bigKColor { get; set; }

            /* 0x78 */public Int32 l_lNormalKColor { get; set; }

            /* 0x7C */public Int32 l_lNormalKColor2 { get; set; }

            /* 0x80 */public Int32 l_lBigColorA { get; set; }
            /* 0x84 */public Int32 l_lBigColorB { get; set; }

            /* 0x88 */public Int32 l_lBigKColor2 { get; set; }

            /* 0x8C */public UInt32 wolfDomeAttackWave1Color { get; set; }

            /* 0x90 */public UInt32 wolfDomeAttackWave2Color { get; set; }

            /* 0x94 */public UInt32 lightSwordGlowColor { get; set; }

            /* 0x98 */public UInt32 lanternColor { get; set; }

            /* 0x9C */public Int32 spawnInfo { get; set; }

            /* 0xA0 */public UInt16 shopItemInfoNumEntries { get; set; }

            /* 0xA2 */public UInt16 shopItemInfoDataOffset { get; set; }

            /* 0xA4 */public UInt16 returnPlaceSectionOffset { get; set; }

            /* 0xA6 */public Int16 trillDonationGoal { get; set; }

            /* 0xA8 */public byte customGoalValue { get; set; }

            /* 0xA9 */public UInt16 paddinga9 { get; set; }

            /* 0xAB */public byte paddingab { get; set; }

            /* 0xAC */public UInt32 aButtonColor { get; set; }

            /* 0xB0 */public UInt32 bButtonColor { get; set; }

            /* 0xB4 */public UInt32 xButtonColor { get; set; }

            /* 0xB8 */public UInt32 yButtonColor { get; set; }

            /* 0xBC */public UInt32 zButtonColor { get; set; }

            /* 0xC0 */public UInt32 heartColor { get; set; }

            /* 0xC4 */public UInt16 flagCheckInfoNumEntries { get; set; }

            /* 0xC6 */public UInt16 flagCheckInfoDataOffset { get; set; }

            //public UInt16 bgmInfoNumEntries { get; set; } - not sure if needed yet
            //public UInt16 bgmInfoDataOffset { get; set; } - not sure if needed yet
            //public UInt16 fanfareInfoNumEntries { get; set; } - not sure if needed yet
            //public UInt16 fanfareInfoDataOffset { get; set; } - not sure if needed yet
            //public UInt16 sfxInfoNumEntries { get; set; } - not sure if needed yet
            //public UInt16 sfxInfoDataOffset { get; set; } - not sure if needed yet
            //public UInt16 flagCheckInfoNumEntries { get; set; } - 1.4 specific
            //public UInt16 flagCheckInfoDataOffset { get; set; } - 1.4 specific
        }
    }

    public class ReturnPlaceComparison
    {
        public StageIDs stageIDX { get; }
        public sbyte roomNo { get; }
        public sbyte point { get; }
        public sbyte layer { get; }

        public ReturnPlaceComparison(StageIDs stageIDX, sbyte roomNo, sbyte point, sbyte layer)
        {
            this.stageIDX = stageIDX;
            this.roomNo = roomNo;
            this.point = point;
            this.layer = layer;
        }
    }

    public class ReturnPlace
    {
        public StageIDs returnStageIDX { get; }
        public byte returnPoint { get; }
        public byte returnRoomNo { get; }
        public sbyte returnLayer { get; }

        public ReturnPlace(
            StageIDs returnStageIDX,
            byte returnPoint,
            byte returnRoomNo,
            sbyte returnLayer
        )
        {
            this.returnStageIDX = returnStageIDX;
            this.returnPoint = returnPoint;
            this.returnRoomNo = returnRoomNo;
            this.returnLayer = returnLayer;
        }

        public uint asU32()
        {
            uint result = (uint)(((int)returnStageIDX) << 24);
            result |= (uint)(Converter.GcByte(returnPoint) << 16);
            result |= (uint)(Converter.GcByte(returnRoomNo) << 8);
            result |= (uint)(Converter.GcByte(returnLayer));
            return result;
        }
    }
}
