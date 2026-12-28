using System;
using System.Buffers.Binary;
using System.IO;
using System.Text;
using System.Text.Json;

namespace TPRandomizer
{
    // The preview is intentionally NOT a complete ISO patch plan.
    public sealed class IsoGenerationData
    {
        public const int MaxSeedBytes = 64 * 1024 * 1024;
        public const int MaxJsonBytes = 4 * 1024 * 1024;
        public const int HeaderBytes = 32;
        public const int SchemaVersion = 1;
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        private readonly byte[] seed;
        private readonly byte[][] json;
        public bool PatchesResolved { get; }

        public IsoGenerationData(
            byte[] seedBytes,
            bool patchesResolved,
            string cosmeticsJson,
            string dzxJson,
            string bmgJson
        )
        {
            if (seedBytes == null || seedBytes.Length == 0 || seedBytes.Length > MaxSeedBytes)
                throw new InvalidDataException("Invalid seed length.");
            PatchesResolved = patchesResolved;
            json = new[] { EncodeArray(cosmeticsJson), EncodeArray(dzxJson), EncodeArray(bmgJson) };
            if (!patchesResolved)
                foreach (byte[] section in json)
                    if (section.Length != 2 || section[0] != 91 || section[1] != 93)
                        throw new InvalidDataException(
                            "Preview must contain canonical empty arrays."
                        );
            seed = (byte[])seedBytes.Clone();
        }

        private static byte[] EncodeArray(string value)
        {
            if (value == null || Utf8.GetByteCount(value) > MaxJsonBytes)
                throw new InvalidDataException("Invalid JSON section length.");
            byte[] encoded = Utf8.GetBytes(value);
            using var doc = JsonDocument.Parse(encoded, new JsonDocumentOptions { MaxDepth = 64 });
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
                throw new InvalidDataException("Expected JSON array.");
            foreach (var item in doc.RootElement.EnumerateArray())
                if (item.ValueKind != JsonValueKind.Object)
                    throw new InvalidDataException("Expected patch objects.");
            return encoded;
        }

        public void WriteFrame(Stream output)
        {
            byte[] header = new byte[HeaderBytes];
            Encoding.ASCII.GetBytes("TPRISO01").CopyTo(header, 0);
            BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(8), SchemaVersion);
            BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(12), PatchesResolved ? 1u : 0u);
            BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(16), (uint)seed.Length);
            for (int i = 0; i < 3; i++)
                BinaryPrimitives.WriteUInt32BigEndian(
                    header.AsSpan(20 + 4 * i),
                    (uint)json[i].Length
                );
            output.Write(header);
            output.Write(seed);
            foreach (byte[] section in json)
                output.Write(section);
            output.Flush();
        }
    }
}
