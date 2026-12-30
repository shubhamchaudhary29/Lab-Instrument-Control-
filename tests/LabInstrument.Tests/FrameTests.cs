using System.Text;
using LabInstrument.Core;

namespace LabInstrument.Tests;

public class FrameTests
{
    [Fact]
    public void Crc_matches_the_published_check_value()
    {
        Assert.Equal(0x29B1, Crc16.Compute(Encoding.ASCII.GetBytes("123456789")));
    }

    [Fact]
    public void Encode_adds_checksum_and_line_ending()
    {
        Assert.Equal("123456789*29B1\r\n", Frame.Encode("123456789"));
    }

    [Fact]
    public void Decode_returns_the_encoded_payload()
    {
        string line = Frame.Encode("4,READ,A1").TrimEnd();

        Assert.Equal("4,READ,A1", Frame.Decode(line));
    }

    [Theory]
    [InlineData("")]
    [InlineData("123456789")]
    [InlineData("*29B1")]
    [InlineData("123456789*29B2")]
    [InlineData("123456789*29b1")]
    [InlineData("12345*789*29B1")]
    public void Decode_rejects_a_bad_frame(string line)
    {
        Assert.Throws<FrameException>(() => Frame.Decode(line));
    }

    [Theory]
    [InlineData("")]
    [InlineData("1,IDN*")]
    [InlineData("1,IDN\n")]
    [InlineData("1,µ")]
    public void Encode_rejects_a_bad_payload(string payload)
    {
        Assert.Throws<FrameException>(() => Frame.Encode(payload));
    }

    [Fact]
    public void A_frame_can_have_120_bytes_but_not_121()
    {
        Assert.Equal(120, Frame.Encode(new string('a', 113)).Length);
        Assert.Throws<FrameException>(() => Frame.Encode(new string('a', 114)));
    }
}
