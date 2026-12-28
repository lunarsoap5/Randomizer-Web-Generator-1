using System.Text.Json.Serialization;

public class TextureRecolor
{
    public string? ArchiveDirectory { get; set; }
    public List<TextureRecolorOptions>? TextureOptions { get; set; }

    public TextureRecolor() { }

    public TextureRecolor(string arcDir, List<TextureRecolorOptions> texOptions)
    {
        ArchiveDirectory = arcDir;
        TextureOptions = texOptions;
    }
}

public class TextureRecolorOptions
{
    public string? FileName { get; set; }

    [JsonConverter(typeof(TextureIndexJsonConverter))]
    public uint TextureIndex { get; set; } // AABBCCDD; AA Unused; BB Konst idx; CC Tev idx; DD texture/material idx

    [JsonConverter(typeof(JsonStringEnumConverter<TextureRecolorType>))]
    public TextureRecolorType RecolorType { get; set; } // 0 for grayscale, 1 for palette recolor, 2 for hue recolor, 3 for material

    [JsonConverter(typeof(JsonStringEnumConverter<TextureRecolorMode>))]
    public TextureRecolorMode Mode { get; set; } = TextureRecolorMode.SelectedIndex;
    public RgbaColor OldColor { get; set; }
    public RgbaColor NewColor { get; set; }
    public int Tolerance { get; set; }

    public TextureRecolorOptions() { }

    public TextureRecolorOptions(
        string fName,
        uint index,
        TextureRecolorType type,
        RgbaColor oldColor,
        RgbaColor newColor,
        int tol
    )
    {
        FileName = fName;
        TextureIndex = index;
        RecolorType = type;
        OldColor = oldColor;
        NewColor = newColor;
        Tolerance = tol;
    }

    public static TextureRecolorOptions Greyscale(string fName, uint index, RgbaColor newColor)
    {
        return new(
            fName,
            index,
            TextureRecolorType.Greyscale,
            new RgbaColor(0, 0, 0, 0),
            newColor,
            0
        );
    }

    public static TextureRecolorOptions Greyscale(
        string fName,
        uint index,
        RgbaColor newColor,
        TextureRecolorMode mode
    )
    {
        return new(
            fName,
            index,
            TextureRecolorType.Greyscale,
            new RgbaColor(0, 0, 0, 0),
            newColor,
            0
        )
        {
            Mode = mode,
        };
    }

    public static TextureRecolorOptions Palette(
        string fName,
        uint index,
        RgbaColor oldColor,
        RgbaColor newColor,
        int tol = 0,
        TextureRecolorMode mode = TextureRecolorMode.SelectedIndex
    )
    {
        return new(fName, index, TextureRecolorType.Palette, oldColor, newColor, tol)
        {
            Mode = mode,
        };
    }

    public static TextureRecolorOptions Material(string fName, uint index, RgbaColor newColor)
    {
        return new(
            fName,
            index,
            TextureRecolorType.Material,
            new RgbaColor(0, 0, 0, 0),
            newColor,
            0
        );
    }

    public static TextureRecolorOptions Hue(
        string fName,
        uint index,
        RgbaColor oldColor,
        RgbaColor newColor,
        int tol
    )
    {
        return new(fName, index, TextureRecolorType.Hue, oldColor, newColor, tol);
    }

    public static TextureRecolorOptions Hue(
        string fName,
        uint index,
        RgbaColor oldColor,
        RgbaColor newColor,
        int tol,
        TextureRecolorMode mode
    )
    {
        return new(fName, index, TextureRecolorType.Hue, oldColor, newColor, tol) { Mode = mode };
    }
}

/// <summary>Scope of one image recoloring operation within the current model.</summary>
public enum TextureRecolorMode
{
    SelectedIndex = 0,
    SharedImageGroup = 1,
    MatchingTextureName = 2,
}

public enum TextureRecolorType
{
    Greyscale = 0, // Converts the specified texture to a grayscale color and then applies the new color as a "filter" on top of it.
    Palette = 1, // Allows the user to specify a pallette of a single color and replaces that specific color with the new color.
    Hue = 2, // Similar to Palette color but allows for a "tolerance" where the specified color and related colors within a certain range can be replaced.
    Material = 3, // Modifies the colors stored in the MAT3 section of a .bmd file
}

public static class CosmeticFunctions
{
    // Prints a list of materials, their indexes, and any colors associated with registers
    public static void PrintMaterialDescriptions(string fileName)
    {
        var hrtBmd = new BmdFile(fileName);
        byte[] mat3Bytes1 = hrtBmd.GetRawChunk("MAT3");
        var mat31 = new Mat3Chunk(mat3Bytes1);

        // Print exactly where each material's color comes from:
        for (int i = 0; i < mat31.Materials.Count; i++)
            Console.WriteLine(mat31.DescribeMaterial(i));
    }
}
