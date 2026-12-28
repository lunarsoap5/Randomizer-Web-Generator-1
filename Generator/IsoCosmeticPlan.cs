using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace TPRandomizer
{
    // Only MAT3 uses the packed register addressing scheme. TEX1 indexes are
    // ordinary unsigned indices; a standalone BTI has only index zero.
    public static class IsoTextureIndex
    {
        public const byte SkipRegister = 0xFF;

        public static uint Pack(byte reserved, byte konst, byte tev, byte index)
        {
            return ((uint)reserved << 24) | ((uint)konst << 16) | ((uint)tev << 8) | index;
        }

        public static uint Material(
            byte materialIndex,
            byte konst = SkipRegister,
            byte tev = SkipRegister,
            byte reserved = 0xFF
        )
        {
            return Pack(reserved, konst, tev, materialIndex);
        }

        public static string Hex(uint value)
        {
            return "0x" + value.ToString("X8", CultureInfo.InvariantCulture);
        }
    }

    // Immutable input. Factories provide readable definitions and safe defaults;
    // validation happens before any operation is added to the plan.
    public sealed record IsoCosmeticOption(
        string Member,
        uint Index,
        IsoRecolorType Type,
        IsoRgba NewColor,
        IsoRgba OldColor = null,
        int Tolerance = 0,
        IsoRecolorMode Mode = IsoRecolorMode.SelectedIndex
    )
    {
        public static IsoCosmeticOption Greyscale(
            string member,
            uint index,
            IsoRgba color,
            IsoRecolorMode mode = IsoRecolorMode.SelectedIndex
        )
        {
            return new(member, index, IsoRecolorType.Greyscale, color, Mode: mode);
        }

        public static IsoCosmeticOption Palette(
            string member,
            uint index,
            IsoRgba oldColor,
            IsoRgba newColor,
            int tolerance = 0,
            IsoRecolorMode mode = IsoRecolorMode.SelectedIndex
        )
        {
            return new(member, index, IsoRecolorType.Palette, newColor, oldColor, tolerance, mode);
        }

        public static IsoCosmeticOption Hue(
            string member,
            uint index,
            IsoRgba oldColor,
            IsoRgba newColor,
            int tolerance = 0,
            IsoRecolorMode mode = IsoRecolorMode.SelectedIndex
        )
        {
            return new(member, index, IsoRecolorType.Hue, newColor, oldColor, tolerance, mode);
        }

        public static IsoCosmeticOption Material(string member, uint packedIndex, IsoRgba color)
        {
            return new(member, packedIndex, IsoRecolorType.Material, color);
        }
    }

    public sealed class IsoCosmeticPlan
    {
        private readonly List<object> groups = new();
        public int OperationCount { get; private set; }

        private static void ValidatePath(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || path.Length > 512)
                throw new InvalidDataException("Invalid cosmetic path.");

            foreach (string part in path.Split('/'))
            {
                if (string.IsNullOrWhiteSpace(part) || part == "." || part == "..")
                    throw new InvalidDataException("Invalid cosmetic path.");

                foreach (char character in part)
                {
                    if (char.IsControl(character) || character == ':' || character == '\\')
                        throw new InvalidDataException("Invalid cosmetic path.");
                }
            }
        }

        private static void Validate(IsoCosmeticOption option)
        {
            if (option == null)
                throw new InvalidDataException("Missing cosmetic option.");
            ValidatePath(option.Member);
            bool bti = option.Member.EndsWith(".bti", StringComparison.OrdinalIgnoreCase);
            bool model =
                option.Member.EndsWith(".bmd", StringComparison.OrdinalIgnoreCase)
                || option.Member.EndsWith(".bdl", StringComparison.OrdinalIgnoreCase);
            if (
                (!bti && !model)
                || option.NewColor == null
                || !Enum.IsDefined(option.Type)
                || !Enum.IsDefined(option.Mode)
                || option.Tolerance < 0
                || option.Tolerance > 255
                || (
                    (option.Type == IsoRecolorType.Palette || option.Type == IsoRecolorType.Hue)
                    && option.OldColor == null
                )
            )
                throw new InvalidDataException("Invalid cosmetic operation.");
            if (
                bti
                && (
                    option.Index != 0
                    || option.Mode != IsoRecolorMode.SelectedIndex
                    || option.Type == IsoRecolorType.Material
                )
            )
                throw new InvalidDataException(
                    "Standalone BTI requires texture index zero and SelectedIndex."
                );
            if (option.Type == IsoRecolorType.Material)
            {
                byte konst = (byte)(option.Index >> 16),
                    tev = (byte)(option.Index >> 8);
                if (
                    !model
                    || option.Mode != IsoRecolorMode.SelectedIndex
                    || (konst > 3 && konst != IsoTextureIndex.SkipRegister)
                    || (tev > 3 && tev != IsoTextureIndex.SkipRegister)
                    || (
                        konst == IsoTextureIndex.SkipRegister && tev == IsoTextureIndex.SkipRegister
                    )
                )
                    throw new InvalidDataException("Invalid MAT3 register selection.");
            }
            else if (option.Index >= ushort.MaxValue)
                throw new InvalidDataException("Texture index exceeds TEX1 index range.");
        }

        public void Add(string archive, IsoCosmeticOption option)
        {
            AddGroup(archive, option);
        }

        // A group is an ordered batch in one archive. Never sort, deduplicate,
        // or merge across groups: later operations see earlier edits.
        public void AddGroup(string archive, params IsoCosmeticOption[] options)
        {
            ValidatePath(archive);
            if (
                !archive.StartsWith("res/", StringComparison.Ordinal)
                || !archive.EndsWith(".arc", StringComparison.OrdinalIgnoreCase)
                || options == null
                || options.Length == 0
            )
                throw new InvalidDataException("Invalid cosmetic archive group.");
            var snapshot = options.ToArray();
            foreach (var option in snapshot)
                Validate(option);
            int count = checked(OperationCount + snapshot.Length);
            var textureOptions = new object[snapshot.Length];
            for (int i = 0; i < snapshot.Length; i++)
            {
                var option = snapshot[i];
                textureOptions[i] = new
                {
                    FileName = option.Member,
                    TextureIndex = IsoTextureIndex.Hex(option.Index),
                    RecolorType = option.Type.ToString(),
                    Mode = option.Mode.ToString(),
                    OldColor = option.OldColor ?? new IsoRgba(0, 0, 0, 0),
                    NewColor = option.NewColor,
                    Tolerance = option.Tolerance,
                };
            }
            groups.Add(new { ArchiveDirectory = archive, TextureOptions = textureOptions });
            OperationCount = count;
        }

        public string BuildJson()
        {
            string json = JsonSerializer.Serialize(groups);
            if (Encoding.UTF8.GetByteCount(json) > IsoGenerationData.MaxJsonBytes)
                throw new InvalidDataException("Patch section exceeds contract size.");
            return json;
        }
    }
}
