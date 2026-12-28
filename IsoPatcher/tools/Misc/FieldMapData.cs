using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Text;

public class dMenu_Fmap_portal_data_c
{
    public struct data
    {
        public byte mSelectWarpPt;
        public byte mRegionNo;
        public string mStageName;
        public byte mRoomNo;
        public sbyte mWarpPlayerNo; // adjusted per note above
        public ushort mMessageID;
        public byte mStageNo;
        public byte mSwitchNo;
        public float xPosition;
        public float yPosition;
        public float zPosition;

        public data(
            byte selectWarpPt,
            byte regionNo,
            string stageName,
            byte roomNo,
            sbyte warpPlayerNo,
            ushort messageId,
            byte stageNo,
            byte switchNo,
            float x,
            float y,
            float z
        )
        {
            mSelectWarpPt = selectWarpPt;
            mRegionNo = regionNo;
            mStageName = stageName;
            mRoomNo = roomNo;
            mWarpPlayerNo = warpPlayerNo;
            mMessageID = messageId;
            mStageNo = stageNo;
            mSwitchNo = switchNo;
            xPosition = x;
            yPosition = y;
            zPosition = z;
        }
    }

    /* 0x0 */public uint version;

    /* 0x4 */public uint fileSize;

    /* 0x8 */public byte mCount;

    /* 0xC */public List<data> mData = new();
}

public static partial class FieldMapTools
{
    /// <summary>Original randomizer portal definitions, in legacy order. A fresh list per call.</summary>
    public static List<dMenu_Fmap_portal_data_c.data> GetRandomizerPortals()
    {
        return new List<dMenu_Fmap_portal_data_c.data>()
        {
            new(0, 1, "F_SP104", 1, -2, 0x05DB, 0, 0x34, -17.6484375f, 6230.0f, 156389.141f), // Ordon Portal
            new(1, 2, "F_SP108", 0, -2, 0x05DA, 2, 0x47, 1855.0f, 1856.81128f, 134791.0f), // South Faron Portal
            new(2, 2, "F_SP108", 6, -2, 0x05D9, 2, 0x2, -16950.0f, 1875.0f, 118800.0f), // North Faron Portal
            new(3, 3, "F_SP121", 3, 1, 0x05D3, 6, 0x15, 41894.2422f, -1200.0f, 57291.7266f), // Kak Gorge Portal
            new(4, 3, "F_SP109", 0, 0xE, 0x05D8, 3, 0x1F, 91115.0f, 6000.0f, 61754.0f), // Kak Village Portal
            new(5, 3, "F_SP110", 3, 2, 0x05D7, 3, 0x15, 113800.0f, 5000.0f, 1600.0f), // Death Mountain Portal
            new(6, 3, "F_SP121", 0, 3, 0x05D2, 6, 0x63, 84800.0f, 5700.0f, -26735.0f), // Eldin Field Portal
            new(7, 4, "F_SP122", 8, -2, 0x05D6, 6, 0x3, -20000.0f, 8340.0f, 10662.0f), // West CT Portal
            new(8, 4, "F_SP115", 0, -2, 0x05D4, 4, 0xA, -51516.2109f, -2470.0f, 53531.9336f), // Lake Hylia Portal
            new(9, 4, "F_SP113", 0, -2, 0x05D5, 4, 0x2, 4976.0f, 6000.0f, -110750.0f), // ZD Portal
            new(10, 4, "F_SP126", 0, 5, 0x05CF, 4, 0x15, 39074.0f, 6670.0f, -91401.8781f), // UZR Portal
            new(11, 5, "F_SP125", 4, 5, 0x05CD, 10, 0x28, -134200.156f, 15000.0f, 5708.23047f), // Mirror Chamber Portal
            new(12, 6, "F_SP114", 1, 2, 0x05D1, 8, 0x15, -52424.1289f, 6779.820f, -94607.63f), // Snowpeak Portal
            new(13, 2, "F_SP117", 1, -2, 0x05CE, 7, 0x64, -35000.0f, 7000.0f, 110065.0f), // Sacred Grove Portal
            new(14, 5, "F_SP124", 0, 3, 0x05D0, 10, 0x15, -135884.859f, 8000.0f, 80633.7578f), // Gerudo Desert Portal
            new(15, 6, "F_SP114", 1, 7, 0x06D0, 8, 0x8, -102424.125f, 6780.0f, -20670.6328f), // Custom - SPR Portal
        };
    }

    public static byte[] GeneratePortalDataBytes()
    {
        return SerializePortalData(GetRandomizerPortals());
    }

    /// <summary>Version 8 field-map data; 12-byte header and 28-byte records, big endian.</summary>
    public static byte[] SerializePortalData(IReadOnlyList<dMenu_Fmap_portal_data_c.data> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        if (entries.Count > byte.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(entries));
        byte[] bytes = new byte[12 + 28 * entries.Count];
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(0, 4), 8);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(4, 4), (uint)bytes.Length);
        bytes[8] = (byte)entries.Count;
        for (int i = 0; i < entries.Count; i++)
        {
            var e = entries[i];
            if (string.IsNullOrEmpty(e.mStageName) || e.mStageName.Length > 8)
                throw new ArgumentException("Invalid portal stage name.", nameof(entries));
            foreach (char c in e.mStageName)
                if (c < 0x20 || c > 0x7e)
                    throw new ArgumentException("Non-ASCII portal stage name.", nameof(entries));
            if (
                !float.IsFinite(e.xPosition)
                || !float.IsFinite(e.yPosition)
                || !float.IsFinite(e.zPosition)
            )
                throw new ArgumentException("Invalid portal coordinates.", nameof(entries));
            Span<byte> r = bytes.AsSpan(12 + 28 * i, 28);
            r[0] = e.mSelectWarpPt;
            r[1] = e.mRegionNo;
            Encoding.ASCII.GetBytes(e.mStageName.AsSpan(), r.Slice(2, 8));
            r[10] = e.mRoomNo;
            r[11] = unchecked((byte)e.mWarpPlayerNo);
            BinaryPrimitives.WriteUInt16BigEndian(r.Slice(12, 2), e.mMessageID);
            r[14] = e.mStageNo;
            r[15] = e.mSwitchNo;
            BinaryPrimitives.WriteSingleBigEndian(r.Slice(16, 4), e.xPosition);
            BinaryPrimitives.WriteSingleBigEndian(r.Slice(20, 4), e.yPosition);
            BinaryPrimitives.WriteSingleBigEndian(r.Slice(24, 4), e.zPosition);
        }
        return bytes;
    }
}
