using LabInstrument.Core;

namespace LabInstrument.Tests;

public class PlateReaderClientTests
{
    private readonly FakeTransport _transport = new();
    private readonly PlateReaderClient _client;

    public PlateReaderClientTests()
    {
        _client = new PlateReaderClient(_transport, TimeSpan.FromMilliseconds(100));
    }

    [Fact]
    public async Task Reads_the_identity()
    {
        _transport.AddReply(Line("1,OK,IDN,PR-96,1.0,SN0001"));

        InstrumentIdentity identity = await _client.GetIdentityAsync();

        Assert.Equal(new InstrumentIdentity("PR-96", "1.0", "SN0001"), identity);
    }

    [Fact]
    public async Task Sends_the_same_frame_again_after_a_timeout()
    {
        _transport.AddReply();
        _transport.AddReply(Line("1,OK,STATUS,IDLE,24.5"));

        InstrumentStatus status = await _client.GetStatusAsync();

        Assert.Equal(new InstrumentStatus("IDLE", 24.5m), status);
        Assert.Equal(2, _transport.SentFrames.Count);
        Assert.Equal(_transport.SentFrames[0], _transport.SentFrames[1]);
    }

    [Fact]
    public async Task Gives_up_after_three_timeouts()
    {
        await Assert.ThrowsAsync<InstrumentTimeoutException>(() => _client.GetStatusAsync());

        Assert.Equal(3, _transport.SentFrames.Count);
    }

    [Fact]
    public async Task Retries_when_the_reply_is_corrupted()
    {
        _transport.AddReply("1,OK,READ,A1,0.532*0000");
        _transport.AddReply(Line("1,OK,READ,A1,0.532"));

        Assert.Equal(0.532m, await _client.ReadWellAsync("A1"));
        Assert.Equal(2, _transport.SentFrames.Count);
    }

    [Fact]
    public async Task Retries_when_the_instrument_reports_a_bad_checksum()
    {
        _transport.AddReply(Line("0,ERR,10,BAD_CRC"));
        _transport.AddReply(Line("1,OK,READ,A1,0.532"));

        Assert.Equal(0.532m, await _client.ReadWellAsync("A1"));
        Assert.Equal(2, _transport.SentFrames.Count);
    }

    [Fact]
    public async Task Ignores_a_reply_with_another_sequence_number()
    {
        _transport.AddReply(Line("999,OK,READ,A1,3.000"), Line("1,OK,READ,A1,0.532"));

        Assert.Equal(0.532m, await _client.ReadWellAsync("A1"));
        Assert.Single(_transport.SentFrames);
    }

    [Theory]
    [InlineData(11, "UNKNOWN_COMMAND")]
    [InlineData(12, "BAD_PARAMETER")]
    [InlineData(13, "NOT_READY")]
    [InlineData(20, "HARDWARE")]
    public async Task Does_not_retry_other_errors(int code, string name)
    {
        _transport.AddReply(Line($"1,ERR,{code},{name}"));

        var error = await Assert.ThrowsAsync<InstrumentErrorException>(() => _client.ReadWellAsync("Z9"));

        Assert.Equal(code, error.Code);
        Assert.Single(_transport.SentFrames);
    }

    [Fact]
    public async Task Rejects_a_reading_for_another_well()
    {
        _transport.AddReply(Line("1,OK,READ,B1,0.532"));

        await Assert.ThrowsAsync<UnexpectedReplyException>(() => _client.ReadWellAsync("A1"));
    }

    [Fact]
    public async Task Sequence_number_returns_to_1_after_999()
    {
        for (int i = 1; i <= 999; i++)
        {
            _transport.AddReply(Line($"{i},OK,RESET"));
            await _client.ResetAsync();
        }

        _transport.AddReply(Line("1,OK,RESET"));
        await _client.ResetAsync();

        Assert.StartsWith("1,RESET*", _transport.SentFrames[^1]);
    }

    [Fact]
    public async Task Cancelling_stops_the_wait_without_a_retry()
    {
        using var cancellation = new CancellationTokenSource();
        Task<InstrumentStatus> request = _client.GetStatusAsync(cancellation.Token);
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => request);
        Assert.Single(_transport.SentFrames);
    }

    private static string Line(string payload) => Frame.Encode(payload).TrimEnd();
}
