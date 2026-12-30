using System.Globalization;
using System.Text;

namespace LabInstrument.Core;

/// <summary>Converts between a payload and a frame: payload*CRC\r\n</summary>
public static class Frame
{
    public const string LineEnding = "\r\n";
    public const int MaxLength = 120;

    private const int ChecksumLength = 5; // '*' and 4 hex digits

    public static string Encode(string payload)
    {
        if (payload.Length == 0 || payload.Contains('*') || payload.Any(c => c < ' ' || c > '~'))
        {
            throw new FrameException("The payload must be printable ASCII without '*'.");
        }

        string frame = $"{payload}*{Checksum(payload)}{LineEnding}";
        if (frame.Length > MaxLength)
        {
            throw new FrameException($"The frame is longer than {MaxLength} bytes.");
        }

        return frame;
    }

    /// <summary>Checks a line (without its line ending) and returns the payload.</summary>
    public static string Decode(string line)
    {
        int starIndex = line.Length - ChecksumLength;
        bool tooLong = line.Length + LineEnding.Length > MaxLength;
        if (tooLong || starIndex < 1 || line.IndexOf('*') != starIndex)
        {
            throw new FrameException("The frame is not in the form payload*CRC.");
        }

        string payload = line[..starIndex];
        string receivedChecksum = line[(starIndex + 1)..];
        if (receivedChecksum != Checksum(payload))
        {
            throw new FrameException("The frame checksum is wrong.");
        }

        return payload;
    }

    private static string Checksum(string payload)
    {
        ushort crc = Crc16.Compute(Encoding.ASCII.GetBytes(payload));
        return crc.ToString("X4", CultureInfo.InvariantCulture);
    }
}
