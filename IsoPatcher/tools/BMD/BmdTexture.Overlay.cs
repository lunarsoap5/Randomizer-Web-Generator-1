using System;
using System.IO;

public partial class BmdTexture
{
    private static byte DesaturateRgb565(ushort rgb565)
    {
        uint r = ((uint)rgb565 & 0xF800) >> 11;
        uint g = ((uint)rgb565 & 0x07E0) >> 5;
        uint b = (uint)rgb565 & 0x001F;

        uint combined =
            30480413u * r +
            49085341u * g +
            8312839u * b;

        byte shifted = (byte)((combined >> 24) & 0xFF);

        if (shifted < 0xFF &&
            (combined & 0x00800000) != 0)
        {
            shifted++;
        }

        return shifted;
    }

    private static byte BlendOverlayChannel(
        byte gray,
        byte color
    )
    {
        uint value;

        if (gray <= 0x7F)
        {
            value = 2u * gray * color;
        }
        else
        {
            uint multiplier = 2u * (255u - gray);

            value = 255u * 255u -
                    multiplier * (255u - color);
        }

        return (byte)((value + 1u + (value >> 8)) >> 8);
    }

    private static ushort BlendOverlayRgb565(
        byte gray,
        RgbaColor color
    )
    {
        uint r = BlendOverlayChannel(gray, color.R);
        uint g = BlendOverlayChannel(gray, color.G);
        uint b = BlendOverlayChannel(gray, color.B);

        return (ushort)(
            ((r & 0xF8) << 8) |
            ((g & 0xFC) << 3) |
            ((b & 0xF8) >> 3)
        );
    }

    private static uint SwapCmprIndexBits(
        bool leftIsGreater,
        uint bits
    )
    {
        if (leftIsGreater)
        {
            return bits ^ 0x55555555u;
        }

        uint mask =
            ((bits >> 1) & 0x55555555u) ^
            0x55555555u;

        return bits ^ mask;
    }

    public void RecolorCmprOverlay(RgbaColor color)
    {
        if (ImageFormat != 0x0E)
        {
            throw new InvalidOperationException(
                "Texture is not CMPR."
            );
        }

        if (ImageData.Length != ComputeImageDataSize() ||
            ImageData.Length % 8 != 0)
        {
            throw new InvalidDataException(
                "Invalid CMPR image data length."
            );
        }

        // Build the same 256-entry lookup table
        // used by the original C++ implementation.
        ushort[] recolors = new ushort[256];

        for (int i = 0; i < recolors.Length; i++)
        {
            recolors[i] = BlendOverlayRgb565(
                (byte)i,
                color
            );
        }

        byte[] data = (byte[])ImageData.Clone();

        // Each CMPR sub-block is eight bytes.
        // ImageData includes all mipmap levels.
        for (int offset = 0; offset < data.Length; offset += 8)
        {
            ushort left = ReadU16(data, offset);
            ushort right = ReadU16(data, offset + 2);

            bool leftIsGreater = left > right;

            ushort leftNew =
                recolors[DesaturateRgb565(left)];

            ushort rightNew =
                recolors[DesaturateRgb565(right)];

            bool needsBitSwap = false;

            if (leftIsGreater)
            {
                if (leftNew == rightNew)
                {
                    // Preserve four-color mode when
                    // both endpoints become identical.
                    if ((leftNew & 0x1F) == 0)
                    {
                        leftNew++;
                    }

                    rightNew = (ushort)(leftNew - 1);
                }
                else if (leftNew < rightNew)
                {
                    needsBitSwap = true;
                }
            }
            else if (leftNew > rightNew)
            {
                needsBitSwap = true;
            }

            if (needsBitSwap)
            {
                ushort temp = leftNew;
                leftNew = rightNew;
                rightNew = temp;

                uint bits = ReadU32(data, offset + 4);

                bits = SwapCmprIndexBits(
                    leftIsGreater,
                    bits
                );

                WriteU32(data, offset + 4, bits);
            }

            WriteU16(data, offset, leftNew);
            WriteU16(data, offset + 2, rightNew);
        }

        ImageData = data;
    }
}