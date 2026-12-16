namespace Otium.Engine;

/// <summary>The CRC32 the game lists use (IEEE 802.3, as in zip), fed piece by piece.</summary>
sealed class Crc32
{
    static readonly uint[] Table = MakeTable();
    uint state = 0xFFFFFFFF;

    public void Append(ReadOnlySpan<byte> data)
    {
        uint c = state;
        foreach (byte b in data) c = Table[(c ^ b) & 0xFF] ^ (c >> 8);
        state = c;
    }

    public uint GetCurrentHashAsUInt32() => ~state;

    static uint[] MakeTable()
    {
        var table = new uint[256];
        for (uint i = 0; i < 256; i++)
        {
            uint c = i;
            for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
            table[i] = c;
        }
        return table;
    }
}
