// Adapted from GCRebuilder 1.3 (info.cs and TOC.cs).
using System;
using System.Buffers.Binary;
using System.IO;
using System.Text;

public sealed class BnrFile
{
    public static int Width = 96;
    public static int Height = 32;
    static int ImageOffset = 0x20;
    static int TextOffset = 0x1820;
    static int EntrySize = 0x140;
    byte[] data;
    Encoding encoding;

    public string Version { get; }
    public int LanguageCount
    {
        get { return Version == "BNR2" ? 6 : 1; }
    }
    public int CodePage
    {
        get { return encoding.CodePage; }
    }

    public enum Language
    {
        English,
        German,
        French,
        Spanish,
        Italian,
        Dutch,
    }

    public sealed record Metadata(
        string ShortName,
        string ShortMaker,
        string LongName,
        string LongMaker,
        string Description
    );

    static BnrFile()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    public static BnrFile Load(string path, bool japaneseBnr1 = false)
    {
        return new BnrFile(File.ReadAllBytes(path), japaneseBnr1);
    }

    public byte[] ToArray()
    {
        return (byte[])data.Clone();
    }

    public void Save(string path)
    {
        File.WriteAllBytes(path, data);
    }

    // Writes at the current position; does not close the stream.
    public void Save(Stream stream)
    {
        stream.Write(data, 0, data.Length);
    }

    // BNR1 has no region marker: specify japaneseBnr1 for Japanese titles.
    public BnrFile(byte[] bytes, bool japaneseBnr1 = false)
    {
        if (bytes == null)
        {
            throw new ArgumentNullException(nameof(bytes));
        }
        if (bytes.Length < 4)
        {
            throw new InvalidDataException("Missing BNR header.");
        }
        Version = Encoding.ASCII.GetString(bytes, 0, 4);
        if (Version != "BNR1" && Version != "BNR2")
        {
            throw new InvalidDataException("Expected BNR1 or BNR2.");
        }
        if (bytes.Length != TextOffset + EntrySize * LanguageCount)
        {
            throw new InvalidDataException("Unexpected BNR file size.");
        }

        data = (byte[])bytes.Clone();
        encoding = Encoding.GetEncoding(
            Version == "BNR1" && japaneseBnr1 ? 932 : 1252,
            EncoderFallback.ExceptionFallback,
            DecoderFallback.ReplacementFallback
        );
    }

    private int EntryOffset(int index)
    {
        if (index < 0 || index >= LanguageCount)
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }
        return TextOffset + index * EntrySize;
    }

    private string ReadText(int offset, int size)
    {
        int end = Array.IndexOf(data, (byte)0, offset, size);
        return encoding.GetString(data, offset, end < 0 ? size : end - offset);
    }

    public Metadata GetMetadata(int languageIndex = 0)
    {
        int p = EntryOffset(languageIndex);
        return new Metadata(
            ReadText(p, 32),
            ReadText(p + 32, 32),
            ReadText(p + 64, 64),
            ReadText(p + 128, 64),
            ReadText(p + 192, 128)
        );
    }

    public Metadata GetMetadata(Language language)
    {
        return GetMetadata((int)language);
    }

    private void WriteText(byte[] target, int offset, int size, string value)
    {
        if (value == null)
        {
            throw new ArgumentNullException(nameof(value));
        }
        if (value.Contains('\0'))
        {
            throw new ArgumentException("Embedded NUL is not allowed.");
        }
        byte[] bytes = encoding.GetBytes(value.Replace("\r\n", "\n"));
        if (bytes.Length >= size)
        {
            throw new ArgumentException($"Text exceeds {size - 1} encoded bytes.");
        }
        Array.Copy(bytes, 0, target, offset, bytes.Length);
    }

    public void SetMetadata(Metadata metadata, int languageIndex = 0)
    {
        if (metadata == null)
        {
            throw new ArgumentNullException(nameof(metadata));
        }
        int p = EntryOffset(languageIndex);
        // Stage the entire entry so invalid input cannot partially modify the file.
        byte[] entry = new byte[EntrySize];
        WriteText(entry, 0, 32, metadata.ShortName);
        WriteText(entry, 32, 32, metadata.ShortMaker);
        WriteText(entry, 64, 64, metadata.LongName);
        WriteText(entry, 128, 64, metadata.LongMaker);
        WriteText(entry, 192, 128, metadata.Description);
        Array.Copy(entry, 0, data, p, EntrySize);
    }

    public void SetMetadata(Metadata metadata, Language language)
    {
        SetMetadata(metadata, (int)language);
    }

    private static int PixelOffset(int x, int y)
    {
        return ImageOffset + 2 * (((y / 4) * (Width / 4) + x / 4) * 16 + (y % 4) * 4 + x % 4);
    }

    private static byte Expand(int value, int max)
    {
        return (byte)((value * 255 + max / 2) / max);
    }

    private static int Quantize(byte value, int max)
    {
        return (value * max + 127) / 255;
    }

    // Row-major RGBA8, top-left origin, 12,288 bytes.
    public byte[] GetImageRgba()
    {
        byte[] rgba = new byte[Width * Height * 4];
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                int v = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(PixelOffset(x, y), 2));
                int p = (y * Width + x) * 4;
                if ((v & 0x8000) != 0)
                {
                    rgba[p] = Expand((v >> 10) & 31, 31);
                    rgba[p + 1] = Expand((v >> 5) & 31, 31);
                    rgba[p + 2] = Expand(v & 31, 31);
                    rgba[p + 3] = 255;
                }
                else
                {
                    rgba[p] = Expand((v >> 8) & 15, 15);
                    rgba[p + 1] = Expand((v >> 4) & 15, 15);
                    rgba[p + 2] = Expand(v & 15, 15);
                    rgba[p + 3] = Expand((v >> 12) & 7, 7);
                }
            }
        }
        return rgba;
    }

    public void SetImageRgba(byte[] rgba, bool ignoreAlpha = true)
    {
        if (rgba == null || rgba.Length != Width * Height * 4)
        {
            throw new ArgumentException("Expected 96x32 RGBA8 pixels.", nameof(rgba));
        }
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                int p = (y * Width + x) * 4;
                int r = rgba[p],
                    g = rgba[p + 1],
                    b = rgba[p + 2],
                    a = rgba[p + 3];
                int v =
                    ignoreAlpha || a == 255
                        ? 0x8000
                            | (Quantize((byte)r, 31) << 10)
                            | (Quantize((byte)g, 31) << 5)
                            | Quantize((byte)b, 31)
                        : (Quantize((byte)a, 7) << 12)
                            | (Quantize((byte)r, 15) << 8)
                            | (Quantize((byte)g, 15) << 4)
                            | Quantize((byte)b, 15);
                BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(PixelOffset(x, y), 2), (ushort)v);
            }
        }
    }

    // Original editor's uncompressed 16-bit RGB555 BMP workflow.
    // Also accepts uncompressed 24/32-bit BMPs. BMP has no reliable alpha in BI_RGB.
    public void ImportBmp(string path)
    {
        ImportBmp(File.ReadAllBytes(path));
    }

    // Reads the remaining standalone BMP from the current position; leaves stream open.
    // Limit applies to the complete BMP, including any trailing bytes.
    public void ImportBmp(Stream stream, int maxBytes = 1024 * 1024)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanRead)
            throw new ArgumentException("Readable stream required.", nameof(stream));
        if (maxBytes < 54)
            throw new ArgumentOutOfRangeException(nameof(maxBytes));
        using var buffer = new MemoryStream();
        byte[] chunk = new byte[Math.Min(8192, maxBytes)];
        while (true)
        {
            int count = stream.Read(chunk, 0, chunk.Length);
            if (count == 0)
                break;
            if (buffer.Length + count > maxBytes)
                throw new InvalidDataException("BMP exceeds size limit.");
            buffer.Write(chunk, 0, count);
        }
        ImportBmp(buffer.ToArray());
    }

    public void ExportBmp(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        stream.Write(GetBmp());
    }

    public void ImportBmp(byte[] bmp)
    {
        if (bmp == null || bmp.Length < 54 || bmp[0] != 'B' || bmp[1] != 'M')
        {
            throw new InvalidDataException("Invalid BMP header.");
        }
        int I32(int p)
        {
            return BinaryPrimitives.ReadInt32LittleEndian(bmp.AsSpan(p, 4));
        }
        int U16(int p)
        {
            return BinaryPrimitives.ReadUInt16LittleEndian(bmp.AsSpan(p, 2));
        }
        int start = I32(10),
            dib = I32(14),
            w = I32(18),
            h = I32(22),
            bits = U16(28);
        if (
            dib < 40
            || w != Width
            || (h != Height && h != -Height)
            || U16(26) != 1
            || I32(30) != 0
            || (bits != 16 && bits != 24 && bits != 32)
        )
        {
            throw new InvalidDataException(
                "Expected uncompressed 96x32 RGB555, 24-bit or 32-bit BMP."
            );
        }
        int stride = ((Width * bits + 31) / 32) * 4;
        if (start < 14L + dib || start + (long)stride * Height > bmp.Length)
        {
            throw new InvalidDataException("Truncated or invalid BMP pixels.");
        }
        byte[] rgba = new byte[Width * Height * 4];
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                int p = start + (h > 0 ? Height - 1 - y : y) * stride + x * (bits / 8);
                int q = (y * Width + x) * 4;
                if (bits == 16)
                {
                    int v = U16(p);
                    rgba[q] = Expand((v >> 10) & 31, 31);
                    rgba[q + 1] = Expand((v >> 5) & 31, 31);
                    rgba[q + 2] = Expand(v & 31, 31);
                }
                else
                {
                    rgba[q] = bmp[p + 2];
                    rgba[q + 1] = bmp[p + 1];
                    rgba[q + 2] = bmp[p];
                }
                rgba[q + 3] = 255;
            }
        }
        SetImageRgba(rgba);
    }

    public void ExportBmp(string path)
    {
        File.WriteAllBytes(path, GetBmp());
    }

    public byte[] GetBmp()
    {
        const int start = 54;
        int stride = Width * 2;
        byte[] bmp = new byte[start + stride * Height];
        void I32(int p, int v)
        {
            BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(p, 4), v);
        }
        void U16(int p, ushort v)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(bmp.AsSpan(p, 2), v);
        }
        bmp[0] = (byte)'B';
        bmp[1] = (byte)'M';
        I32(2, bmp.Length);
        I32(10, start);
        I32(14, 40);
        I32(18, Width);
        I32(22, Height);
        U16(26, 1);
        U16(28, 16);
        I32(34, stride * Height);
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                int v = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(PixelOffset(x, y), 2));
                // Match GCRebuilder's RGB444 -> RGB555 conversion for transparent pixels.
                int rgb =
                    (v & 0x8000) != 0
                        ? v & 0x7fff
                        : (((v >> 8) & 15) << 11) | (((v >> 4) & 15) << 6) | ((v & 15) << 1);
                U16(start + (Height - 1 - y) * stride + x * 2, (ushort)rgb);
            }
        }
        return bmp;
    }
}
