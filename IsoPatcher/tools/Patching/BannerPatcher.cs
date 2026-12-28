namespace RarcTools.Patching;

/// <summary>Edits opening.bnr in one ISO operation. BNR1 encoding is caller-selected;
/// BNR2 language indices follow BnrFile. Does not own the ISO or streams.</summary>
public sealed class BannerPatcher
{
    private readonly IsoPatcher patcher;
    private readonly bool japaneseBnr1;
    private readonly string path;

    public BannerPatcher(IsoPatcher patcher, bool japaneseBnr1 = false, string path = "opening.bnr")
    {
        ArgumentNullException.ThrowIfNull(patcher);
        this.patcher = patcher;
        this.japaneseBnr1 = japaneseBnr1;
        this.path = path;
    }

    public BnrFile Read()
    {
        return new(patcher.ReadFile(path), japaneseBnr1);
    }

    public IsoPatcher.PatchResult Modify(Action<BnrFile> modify)
    {
        ArgumentNullException.ThrowIfNull(modify);
        byte[] EditBanner(byte[] bytes)
        {
            var banner = new BnrFile(bytes, japaneseBnr1);
            modify(banner);
            return banner.ToArray();
        }
        return patcher.ModifyFile(path, EditBanner);
    }

    public IsoPatcher.PatchResult ModifyMetadata(
        Func<BnrFile.Metadata, BnrFile.Metadata> transform,
        int languageIndex = 0
    )
    {
        ArgumentNullException.ThrowIfNull(transform);
        void EditMetadata(BnrFile banner)
        {
            ApplyMetadata(banner, transform, languageIndex);
        }
        return Modify(EditMetadata);
    }

    private static void ApplyMetadata(
        BnrFile banner,
        Func<BnrFile.Metadata, BnrFile.Metadata> transform,
        int index
    )
    {
        var original = banner.GetMetadata(index);
        var updated = transform(original)
            ?? throw new InvalidOperationException("Metadata transform returned null.");
        if (updated != original)
            banner.SetMetadata(updated, index);
    }

    public IsoPatcher.PatchResult ReplaceImage(byte[] bmp)
    {
        void ImportImage(BnrFile banner)
        {
            banner.ImportBmp(bmp);
        }
        return Modify(ImportImage);
    }

    public IsoPatcher.PatchResult ReplaceImage(Stream bmp)
    {
        void ImportImage(BnrFile banner)
        {
            banner.ImportBmp(bmp);
        }
        return Modify(ImportImage);
    }

    /// <summary>Existing randomizer branding, retaining the description and other languages.
    /// Metadata and image are prepared together before writing the ISO.</summary>
    public IsoPatcher.PatchResult ApplyRandomizerBranding(byte[] bmp, int languageIndex = 0)
    {
        BnrFile.Metadata BrandMetadata(BnrFile.Metadata metadata)
        {
            return metadata with
            {
                ShortName = "TP Randomizer",
                LongName = "Twilight Princess Randomizer",
                ShortMaker = "ZSRTP",
                LongMaker = "ZSRTP",
            };
        }

        void BrandBanner(BnrFile banner)
        {
            ApplyMetadata(banner, BrandMetadata, languageIndex);
            banner.ImportBmp(bmp);
        }
        return Modify(BrandBanner);
    }
}
