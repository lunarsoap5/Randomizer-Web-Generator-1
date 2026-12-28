// C# port of the classic Yaz0 encoder (originally by shevious, based on thakis's yaz0dec).

using System;
using System.IO;

namespace RarcTools
{
    public class Yaz0Encoder
    {
        private const int MaxDistance = 0x1000; // 4096 — max lookback window
        private const int MinMatchLength = 3; // matches shorter than this aren't worth encoding

        private const int MaxMatchLength = 0x111;
        private uint _lookaheadNumBytes;
        private uint _lookaheadMatchPos;
        private bool _lookaheadPending;

        public byte[] Encode(byte[] src)
        {
            ArgumentNullException.ThrowIfNull(src);
            using var ms = new MemoryStream();
            Encode(src, ms);
            return ms.ToArray();
        }

        // Writes at the current position; does not close or flush caller's stream.
        public void Encode(byte[] src, Stream destination)
        {
            ArgumentNullException.ThrowIfNull(src);
            ArgumentNullException.ThrowIfNull(destination);
            if (!destination.CanWrite)
                throw new ArgumentException("Stream must be writable.", nameof(destination));
            Span<byte> header = stackalloc byte[16];
            header.Clear();
            "Yaz0"u8.CopyTo(header);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(
                header[4..],
                (uint)src.Length
            );
            destination.Write(header);
            EncodeYaz0(src, destination);
        }

        // Simple, straightforward match finder: scans backward up to MaxDistance bytes
        // looking for the longest run that matches the data starting at `pos`.
        private uint SimpleEnc(byte[] src, int size, int pos, out uint matchPosOut)
        {
            int startPos = pos - MaxDistance;
            uint numBytes = 1;
            uint matchPos = 0;

            if (startPos < 0)
                startPos = 0;

            int limit = Math.Min(MaxMatchLength, size - pos);
            for (int i = startPos; i < pos; i++)
            {
                int j;
                for (j = 0; j < limit; j++)
                {
                    if (src[i + j] != src[j + pos])
                        break;
                }
                if (j > numBytes)
                {
                    numBytes = (uint)j;
                    matchPos = (uint)i;
                    if (j == limit)
                        break;
                }
            }

            matchPosOut = matchPos;
            if (numBytes == 2)
                numBytes = 1;
            return numBytes;
        }

        private uint NintendoEnc(byte[] src, int size, int pos, out uint matchPosOut)
        {
            uint numBytes;

            if (_lookaheadPending)
            {
                matchPosOut = _lookaheadMatchPos;
                _lookaheadPending = false;
                return _lookaheadNumBytes;
            }

            numBytes = SimpleEnc(src, size, pos, out uint matchPos);
            matchPosOut = matchPos;

            if (numBytes >= MinMatchLength)
            {
                uint numBytes1 = SimpleEnc(src, size, pos + 1, out uint nextMatchPos);
                if (numBytes1 >= numBytes + 2)
                {
                    numBytes = 1;
                    _lookaheadPending = true;
                    _lookaheadNumBytes = numBytes1;
                    _lookaheadMatchPos = nextMatchPos;
                }
            }

            return numBytes;
        }

        private void EncodeYaz0(byte[] src, Stream dstStream)
        {
            int srcSize = src.Length;
            int srcPos = 0;

            byte[] dst = new byte[24]; // 8 codes * 3 bytes maximum
            int dstPos = 0;
            byte[] outputBuffer = new byte[32768];
            int outputCount = 0;

            void EmitGroup(byte code, int count)
            {
                if (outputCount + count + 1 > outputBuffer.Length)
                {
                    dstStream.Write(outputBuffer, 0, outputCount);
                    outputCount = 0;
                }
                outputBuffer[outputCount++] = code;
                Buffer.BlockCopy(dst, 0, outputBuffer, outputCount, count);
                outputCount += count;
            }

            uint validBitCount = 0; // number of valid bits left in "code" byte
            byte currCodeByte = 0;

            // Reset lookahead state for this encode pass
            _lookaheadPending = false;
            _lookaheadNumBytes = 0;
            _lookaheadMatchPos = 0;

            while (srcPos < srcSize)
            {
                uint numBytes = NintendoEnc(src, srcSize, srcPos, out uint matchPos);

                if (numBytes < MinMatchLength)
                {
                    // Straight copy of a single literal byte
                    dst[dstPos] = src[srcPos];
                    dstPos++;
                    srcPos++;
                    // Set flag bit for straight copy
                    currCodeByte |= (byte)(0x80 >> (int)validBitCount);
                }
                else
                {
                    // RLE (back-reference) part
                    uint dist = (uint)(srcPos - matchPos - 1);

                    if (numBytes >= 0x12) // 3-byte encoding
                    {
                        byte byte1 = (byte)(0 | (dist >> 8));
                        byte byte2 = (byte)(dist & 0xFF);
                        dst[dstPos++] = byte1;
                        dst[dstPos++] = byte2;

                        // Maximum run length for 3-byte encoding
                        if (numBytes > 0xFF + 0x12)
                            numBytes = 0xFF + 0x12;

                        byte byte3 = (byte)(numBytes - 0x12);
                        dst[dstPos++] = byte3;
                    }
                    else // 2-byte encoding
                    {
                        byte byte1 = (byte)(((numBytes - 2) << 4) | (dist >> 8));
                        byte byte2 = (byte)(dist & 0xFF);
                        dst[dstPos++] = byte1;
                        dst[dstPos++] = byte2;
                    }

                    srcPos += (int)numBytes;
                }

                validBitCount++;

                // Flush eight codes
                if (validBitCount == 8)
                {
                    EmitGroup(currCodeByte, dstPos);

                    currCodeByte = 0;
                    validBitCount = 0;
                    dstPos = 0;
                }
            }

            // Flush any remaining partial code group
            if (validBitCount > 0)
            {
                EmitGroup(currCodeByte, dstPos);
            }
            if (outputCount > 0)
                dstStream.Write(outputBuffer, 0, outputCount);
        }
    }
}
