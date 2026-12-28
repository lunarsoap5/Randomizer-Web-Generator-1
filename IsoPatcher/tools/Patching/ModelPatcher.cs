using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace RarcTools.Patching;

/// <summary>Non-owning adapter for the existing BMD/BTI/MAT3 codecs. No physical asset paths required.</summary>
public sealed class ModelPatcher
{
    private readonly IsoPatcher patcher;

    public ModelPatcher(IsoPatcher patcher)
    {
        this.patcher = patcher ?? throw new ArgumentNullException(nameof(patcher));
    }

    public BmdFile Read(string archivePath, string memberPath)
    {
        return new(patcher.ReadArchiveMember(archivePath, memberPath));
    }

    public BmdTexture ReadBti(string archivePath, string memberPath)
    {
        return BmdTexture.LoadFromBti(
            patcher.ReadArchiveMember(archivePath, memberPath),
            memberPath
        );
    }

    public BmdFile ReadFile(string path)
    {
        return new(patcher.ReadFile(path));
    }

    public IsoPatcher.PatchResult Modify(
        string archivePath,
        string memberPath,
        Action<BmdFile> edit
    )
    {
        byte[] EditModel(byte[] bytes)
        {
            return EditModelBytes(bytes, edit);
        }
        return patcher.ModifyArchiveMember(archivePath, memberPath, EditModel);
    }

    public IsoPatcher.PatchResult ModifyFile(string path, Action<BmdFile> edit)
    {
        byte[] EditModel(byte[] bytes)
        {
            return EditModelBytes(bytes, edit);
        }
        return patcher.ModifyFile(path, EditModel);
    }

    public IsoPatcher.PatchResult ModifyBti(
        string archivePath,
        string memberPath,
        Action<BmdTexture> edit
    )
    {
        byte[] EditTexture(byte[] bytes)
        {
            return EditBtiBytes(bytes, edit);
        }
        return patcher.ModifyArchiveMember(archivePath, memberPath, EditTexture);
    }

    public IsoPatcher.PatchResult ModifyBtiFile(string path, Action<BmdTexture> edit)
    {
        byte[] EditTexture(byte[] bytes)
        {
            return EditBtiBytes(bytes, edit);
        }
        return patcher.ModifyFile(path, EditTexture);
    }

    public IsoPatcher.PatchResult ReplaceTexture(
        string archivePath,
        string memberPath,
        int index,
        byte[] bti
    )
    {
        void ImportTexture(BmdFile model)
        {
            model.Textures[index].ImportBtiBytes(bti);
        }
        return Modify(archivePath, memberPath, ImportTexture);
    }

    public IsoPatcher.PatchResult ReplaceTexture(
        string archivePath,
        string memberPath,
        int index,
        Stream bti
    )
    {
        return ReplaceTexture(
            archivePath,
            memberPath,
            index,
            BmdFile.ReadBounded(bti, BmdFile.DefaultMaxBytes)
        );
    }

    public static byte[] EditModelBytes(byte[] original, Action<BmdFile> edit)
    {
        ArgumentNullException.ThrowIfNull(edit);
        var model = new BmdFile(original);
        edit(model);
        byte[] result = model.Save();
        if (!result.AsSpan().SequenceEqual(original))
        {
            var check = new BmdFile(result);
            if (check.Textures.Count != model.Textures.Count)
                throw new InvalidDataException("Texture count changed during serialization.");
            for (int i = 0; i < model.Textures.Count; i++)
                if (
                    check.Textures[i].Name != model.Textures[i].Name
                    || !check
                        .Textures[i]
                        .ExportBtiBytes()
                        .AsSpan()
                        .SequenceEqual(model.Textures[i].ExportBtiBytes())
                )
                    throw new InvalidDataException($"Texture {i} did not round-trip.");
        }
        return result;
    }

    // Preserve standalone BTI layout, unused bytes and trailer. If a payload changes size
    // append an aligned copy rather than moving an unknown range. Old data remains inert.
    public static byte[] EditBtiBytes(byte[] original, Action<BmdTexture> edit)
    {
        ArgumentNullException.ThrowIfNull(edit);
        var texture = BmdTexture.LoadFromBti(original);
        byte[] before = texture.ExportBtiBytes();
        int oldImgLen = texture.ImageData.Length,
            oldPalLen = texture.PaletteData.Length;
        edit(texture);
        byte[] after = texture.ExportBtiBytes();
        if (before.AsSpan().SequenceEqual(after))
            return original;
        byte[] result = (byte[])original.Clone();
        uint Read(int offset)
        {
            return System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(
                original.AsSpan(offset, 4)
            );
        }
        void Write(int offset, uint value)
        {
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(
                result.AsSpan(offset, 4),
                value
            );
        }
        uint imgOff = Read(28),
            palOff = Read(12);
        bool overlaps =
            oldPalLen > 0
            && (long)imgOff < (long)palOff + oldPalLen
            && (long)palOff < (long)imgOff + oldImgLen;
        uint Place(byte[] bytes, uint oldOff, int oldLength)
        {
            if (bytes.Length == 0)
                return 0;
            if (
                oldLength == bytes.Length
                && original.AsSpan(checked((int)oldOff), oldLength).SequenceEqual(bytes)
            )
                return oldOff;
            if (oldLength == bytes.Length && !overlaps && oldOff >= 32)
            {
                bytes.CopyTo(result, checked((int)oldOff));
                return oldOff;
            }
            int start = checked((result.Length + 31) & ~31);
            int end = checked(start + bytes.Length);
            if (end > BmdFile.DefaultMaxBytes)
                throw new InvalidDataException("BTI exceeds size limit.");
            Array.Resize(ref result, end);
            bytes.CopyTo(result, start);
            return (uint)start;
        }
        uint img = Place(texture.ImageData, imgOff, oldImgLen);
        uint pal = Place(texture.PaletteData, palOff, oldPalLen);
        for (int j = 0; j < 32; j++)
            if ((j < 12 || j >= 16 && j < 28) && before[j] != after[j])
                result[j] = after[j];
        if (img != imgOff)
            Write(28, img);
        if (pal != palOff && (oldPalLen != 0 || texture.PaletteData.Length != 0))
            Write(12, pal);
        if (!BmdTexture.LoadFromBti(result).ExportBtiBytes().AsSpan().SequenceEqual(after))
            throw new InvalidDataException("BTI did not round-trip.");
        return result;
    }

    // Convert the paths produced by CosmeticFunctions, without relying on the host OS.
    public static string ResolveArchivePath(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        string normalized = path.Replace('\\', '/');
        const string prefix = "extractedISO/root/";
        if (normalized.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            normalized = normalized[prefix.Length..];
        if (normalized.StartsWith("root/", StringComparison.OrdinalIgnoreCase))
            normalized = normalized[5..];
        if (
            !normalized.StartsWith("res/", StringComparison.Ordinal)
            || !normalized.EndsWith(".arc", StringComparison.OrdinalIgnoreCase)
            || normalized
                .Split('/')
                .Any(p => p.Length == 0 || p == "." || p == ".." || p.Contains(':'))
        )
            throw new ArgumentException("Expected an ISO-relative res/...arc path.", nameof(path));
        return normalized;
    }

    public static string ResolveMemberPath(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        string normalized = path.Replace('\\', '/');
        if (
            normalized
                .Split('/')
                .Any(p => p.Length == 0 || p == "." || p == ".." || p.Contains(':'))
        )
            throw new ArgumentException("Expected an archive-relative member path.", nameof(path));
        return normalized;
    }

    public static void Recolor(BmdTexture texture, TextureRecolorOptions options)
    {
        ArgumentNullException.ThrowIfNull(texture);
        ArgumentNullException.ThrowIfNull(options);
        if (options.Tolerance < 0)
            throw new ArgumentOutOfRangeException(nameof(options.Tolerance));
        switch (options.RecolorType)
        {
            case TextureRecolorType.Greyscale:
                texture.TintGrayscale(options.NewColor);
                break;
            case TextureRecolorType.Palette:
                texture.Recolor(
                    new Dictionary<RgbaColor, RgbaColor> { [options.OldColor] = options.NewColor },
                    options.Tolerance
                );
                break;
            case TextureRecolorType.Hue:
                texture.RecolorByHue(options.OldColor, options.NewColor, options.Tolerance);
                break;
            default:
                throw new NotSupportedException($"Invalid texture recolor: {options.RecolorType}.");
        }
    }

    // Resolve against the model as loaded for this operation, not an earlier version
    // of the archive. TEX1 offsets are relative to each individual BTI header.
    public static IReadOnlyList<int> ResolveTextureTargets(
        BmdFile model,
        uint textureIndex,
        TextureRecolorMode mode
    )
    {
        ArgumentNullException.ThrowIfNull(model);
        if (!Enum.IsDefined(mode))
            throw new ArgumentOutOfRangeException(nameof(mode));
        if (textureIndex >= (uint)model.Textures.Count)
            throw new ArgumentOutOfRangeException(nameof(textureIndex));
        int index = (int)textureIndex;
        if (mode == TextureRecolorMode.SelectedIndex)
            return new[] { index };
        if (mode == TextureRecolorMode.MatchingTextureName)
            return Enumerable
                .Range(0, model.Textures.Count)
                .Where(i =>
                    string.Equals(
                        model.Textures[i].Name,
                        model.Textures[index].Name,
                        StringComparison.Ordinal
                    )
                )
                .ToArray();
        byte[] tex1 = model.GetRawChunk("TEX1") ?? throw new InvalidDataException("Missing TEX1.");
        int table = checked((int)BinaryPrimitives.ReadUInt32BigEndian(tex1.AsSpan(12, 4)));
        long ImageStart(int i)
        {
            int h = checked(table + i * 32);
            return (long)h + BinaryPrimitives.ReadUInt32BigEndian(tex1.AsSpan(h + 28, 4));
        }
        long selected = ImageStart(index);
        return Enumerable
            .Range(0, model.Textures.Count)
            .Where(i => ImageStart(i) == selected)
            .ToArray();
    }

    // Each target is recolored exactly once from its own pre-operation contents.
    // Identical decode/encode inputs share a computed result, but distinct palettes,
    // dimensions or encodings are processed independently even if offsets coincide.
    private static void RecolorModelTextures(BmdFile model, TextureRecolorOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (options.RecolorType == TextureRecolorType.Material)
            throw new ArgumentException("Use RecolorMaterial for MAT3 operations.");
        var targets = ResolveTextureTargets(model, options.TextureIndex, options.Mode);
        if (targets.Count == 1)
        {
            Recolor(model.Textures[targets[0]], options);
            return;
        }
        // Export snapshots before changing any target. Use canonical BTI headers with
        // sampler-only fields masked as a conservative cache key for pixel operations.
        var snapshots = targets
            .Select(i => (Index: i, Bytes: model.Textures[i].ExportBtiBytes()))
            .ToArray();
        var cache = new List<(byte[] key, byte[] image, byte[] palette)>();
        foreach (var item in snapshots)
        {
            var texture = model.Textures[item.Index];
            byte[] key = item.Bytes;
            key.AsSpan(6, 2).Clear(); // wrap S/T
            key.AsSpan(16, 8).Clear(); // reserved and sampler filters/LOD limits
            key.AsSpan(25, 3).Clear(); // unknown byte and LOD bias; retain mip count
            var match = cache.FirstOrDefault(c => c.key.AsSpan().SequenceEqual(key));
            if (match.key != null)
            {
                texture.ImageData = (byte[])match.image.Clone();
                texture.PaletteData = (byte[])match.palette.Clone();
            }
            else
            {
                Recolor(texture, options);
                cache.Add(
                    (key, (byte[])texture.ImageData.Clone(), (byte[])texture.PaletteData.Clone())
                );
            }
        }
        model.ReuseSharedRecolorPayloads = true;
    }

    public static void RecolorMaterial(BmdFile model, uint packedIndex, RgbaColor color)
    {
        var mat3 = new Mat3Chunk(
            model.GetRawChunk("MAT3") ?? throw new InvalidDataException("Model has no MAT3.")
        );
        int materialIndex = (byte)packedIndex,
            konstIndex = (byte)(packedIndex >> 16),
            tevIndex = (byte)(packedIndex >> 8);
        var material = mat3.Materials[materialIndex];
        // Same register selection and alpha behavior as the original Program.cs.
        if (konstIndex != 0xFF)
            mat3.SetTevKonstColor(material.KonstColorIdx[konstIndex], color);
        if (tevIndex != 0xFF)
            mat3.SetTevColor(material.TevColorIdx[tevIndex], color.R, color.G, color.B, 255);
        model.SetRawChunk("MAT3", mat3.GetPatchedChunkBytes());
    }

    public static byte[] EditCosmeticBytes(byte[] original, TextureRecolorOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!Enum.IsDefined(options.Mode))
            throw new ArgumentOutOfRangeException(nameof(options.Mode));
        string member = ResolveMemberPath(
            options.FileName ?? throw new ArgumentException("Missing cosmetic file name.")
        );
        string extension = Path.GetExtension(member);
        if (extension.Equals(".bti", StringComparison.OrdinalIgnoreCase))
        {
            if (options.RecolorType == TextureRecolorType.Material)
                throw new ArgumentException("MAT3 requires a BMD/BDL.");
            if (options.Mode != TextureRecolorMode.SelectedIndex)
                throw new ArgumentException(
                    "Group recoloring requires a BMD/BDL; standalone BTI has one texture."
                );
            void RecolorTexture(BmdTexture texture)
            {
                Recolor(texture, options);
            }
            byte[] result = EditBtiBytes(original, RecolorTexture);

            if (result.Length != original.Length)
            {
                throw new InvalidDataException(
                    "Cosmetic recoloring resized a standalone BTI."
                );
            }

            if (!result.AsSpan(0, 32).SequenceEqual(
                original.AsSpan(0, 32)))
            {
                throw new InvalidDataException(
                    "Cosmetic recoloring changed BTI metadata."
                );
            }

            return result;
        }
        if (
            !extension.Equals(".bmd", StringComparison.OrdinalIgnoreCase)
            && !extension.Equals(".bdl", StringComparison.OrdinalIgnoreCase)
        )
            throw new NotSupportedException($"Unsupported cosmetic member: {member}.");
        void EditModel(BmdFile model)
        {
            if (options.RecolorType == TextureRecolorType.Material)
            {
                if (options.Mode != TextureRecolorMode.SelectedIndex)
                    throw new ArgumentException(
                        "Texture group modes do not apply to MAT3 operations."
                    );
                RecolorMaterial(model, options.TextureIndex, options.NewColor);
            }
            else
                RecolorModelTextures(model, options);
        }
        var model = new BmdFile(original);

        // Material recoloring only modifies MAT3.
        if (options.RecolorType == TextureRecolorType.Material)
        {
            if (options.Mode != TextureRecolorMode.SelectedIndex)
            {
                throw new ArgumentException(
                    "Texture group modes do not apply to MAT3 operations."
                );
            }

            RecolorMaterial(
                model,
                options.TextureIndex,
                options.NewColor
            );

            return model.SaveRecolored(Array.Empty<int>());
        }

        // Resolve the textures before modifying their contents.
        IReadOnlyList<int> targets = ResolveTextureTargets(
            model,
            options.TextureIndex,
            options.Mode
        );

        // Apply the existing recoloring algorithm.
        RecolorModelTextures(model, options);

        // Serialize without relocation or resizing.
        return model.SaveRecolored(targets);
    }

    /// <summary>Apply one legacy cosmetic group in original order; one outer archive commit.</summary>
    public IsoPatcher.PatchResult ApplyCosmetics(TextureRecolor group)
    {
        ArgumentNullException.ThrowIfNull(group);
        string path = ResolveArchivePath(
            group.ArchiveDirectory ?? throw new ArgumentException("Missing archive path.")
        );
        void EditArchive(RarcArchive archive)
        {
            ApplyCosmetics(archive, group);
        }
        return patcher.ModifyArchive(path, EditArchive);
    }

    /// <summary>In-memory adapter also useful for read-only validation.</summary>
    public static void ApplyCosmetics(RarcArchive archive, TextureRecolor group)
    {
        ArgumentNullException.ThrowIfNull(archive);
        ArgumentNullException.ThrowIfNull(group);
        foreach (
            var option in group.TextureOptions
                ?? throw new ArgumentException("Missing cosmetic options.")
        )
        {
            string member = ResolveMemberPath(
                option.FileName ?? throw new ArgumentException("Missing member path.")
            );
            archive.ReplaceFile(member, EditCosmeticBytes(archive.ExtractFile(member), option));
        }
    }

    /// <summary>Original BmdTools.replaceModdedTextures targets, with caller-supplied assets.
    /// Separate archive commits; caller should use a disposable working image.</summary>
    public IReadOnlyList<IsoPatcher.PatchResult> ApplyModdedTextures(
        byte[] titleBti,
        byte[] swordBti
    )
    {
        // Validate both incoming textures before committing either archive.
        _ = BmdTexture.LoadFromBti(titleBti);
        _ = BmdTexture.LoadFromBti(swordBti);
        return new[]
        {
            ReplaceTexture("res/Object/Title.arc", "bmdr/titlelogo_r.bmd", 5, titleBti),
            ReplaceTexture("res/Object/Alink.arc", "bmwr/al_swa.bmd", 1, swordBti),
        };
    }
}
