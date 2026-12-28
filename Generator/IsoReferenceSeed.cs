namespace TPRandomizer
{
    // Framework-only placeholder, NOT the game's seed ABI or a playable seed.
    internal static class IsoReferenceSeed
    {
        internal static byte[] Create()
        {
            return new byte[] { 0x00, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07 };
        }
    }
}
