namespace LabInstrument.Core;

/// <summary>CRC-16/CCITT-FALSE: polynomial 0x1021, initial value 0xFFFF.</summary>
public static class Crc16
{
    public static ushort Compute(ReadOnlySpan<byte> data)
    {
        ushort crc = 0xFFFF;

        foreach (byte value in data)
        {
            crc ^= (ushort)(value << 8);

            for (int bit = 0; bit < 8; bit++)
            {
                bool topBitSet = (crc & 0x8000) != 0;
                crc = (ushort)(crc << 1);
                if (topBitSet)
                {
                    crc ^= 0x1021;
                }
            }
        }

        return crc;
    }
}
