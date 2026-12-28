// Yaz0 Decoder - C# port
// Original C++ version 1.0 (20050213) by thakis
// Phase 5A: bounded, stream-based adaptation of the original token decoder.
using System;
using System.Buffers.Binary;
using System.IO;

public class Yaz0dec
{
    public const int DefaultMaxOutputSize = 256 * 1024 * 1024;

    public static bool IsYaz0(ReadOnlySpan<byte> data)
    {
        return data.Length >= 4 && data[..4].SequenceEqual("Yaz0"u8);
    }

    // Strict single-member API. Trailing bytes are permitted (archive padding).
    public static byte[] Decode(byte[] src, int maxOutputSize = DefaultMaxOutputSize)
    {
        ArgumentNullException.ThrowIfNull(src);
        using var input = new MemoryStream(src, writable: false);
        int size = ReadHeader(input, maxOutputSize);
        byte[] result = new byte[size];
        using var output = new MemoryStream(result, writable: true);
        DecodeBody(input, output, size);
        return result;
    }

    // Reads a single member from the current position. Leaves both streams open.
    // On malformed input, destination may contain partial output: discard it.
    public static void Decode(
        Stream source,
        Stream destination,
        int maxOutputSize = DefaultMaxOutputSize
    )
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(destination);
        if (ReferenceEquals(source, destination))
            throw new ArgumentException("Source and destination must be distinct streams.");
        if (!source.CanRead || !destination.CanWrite)
            throw new ArgumentException("Readable source and writable destination required.");
        int size = ReadHeader(source, maxOutputSize);
        DecodeBody(source, destination, size);
    }

    private static int ReadHeader(Stream source, int maxOutputSize)
    {
        if (maxOutputSize < 0)
            throw new ArgumentOutOfRangeException(nameof(maxOutputSize));
        Span<byte> header = stackalloc byte[16];
        try
        {
            source.ReadExactly(header);
        }
        catch (EndOfStreamException ex)
        {
            throw new InvalidDataException("Truncated Yaz0 header.", ex);
        }
        if (!IsYaz0(header))
            throw new InvalidDataException("Invalid Yaz0 magic.");
        uint size = BinaryPrimitives.ReadUInt32BigEndian(header[4..8]);
        if (size > (uint)maxOutputSize || size > (uint)Array.MaxLength)
            throw new InvalidDataException("Yaz0 output exceeds configured size limit.");
        return (int)size;
    }

    private static int ReadTokenByte(Stream source)
    {
        int value = source.ReadByte();
        if (value < 0)
            throw new InvalidDataException("Truncated Yaz0 token.");
        return value;
    }

    private static void DecodeBody(Stream source, Stream destination, int size)
    {
        // The original decoder's dst[copySource] becomes a 4 KiB circular window.
        byte[] history = new byte[4096];
        byte[] buffer = new byte[32768];
        int written = 0,
            buffered = 0;
        void Emit(byte value)
        {
            history[written & 0xFFF] = value;
            written++;
            buffer[buffered++] = value;
            if (buffered == buffer.Length)
            {
                destination.Write(buffer, 0, buffered);
                buffered = 0;
            }
        }

        while (written < size)
        {
            int code = ReadTokenByte(source);
            for (int bit = 7; bit >= 0 && written < size; bit--)
            {
                if ((code & (1 << bit)) != 0)
                {
                    Emit((byte)ReadTokenByte(source));
                }
                else
                {
                    int b1 = ReadTokenByte(source),
                        b2 = ReadTokenByte(source);
                    int distance = ((b1 & 15) << 8 | b2) + 1;
                    int length = b1 >> 4;
                    length = length == 0 ? ReadTokenByte(source) + 0x12 : length + 2;
                    if (distance > written || length > size - written)
                        throw new InvalidDataException("Invalid Yaz0 back-reference.");
                    // Bytewise copy deliberately supports overlapping runs.
                    for (int i = 0; i < length; i++)
                        Emit(history[(written - distance) & 0xFFF]);
                }
            }
        }
        if (buffered != 0)
            destination.Write(buffer, 0, buffered);
    }
}
