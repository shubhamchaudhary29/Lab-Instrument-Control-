using System.Net.Sockets;
using LabInstrument.Core;
using LabInstrument.Simulator;

namespace LabInstrument.Tests;

public class SimulatorTests
{
    [Fact]
    public async Task Reads_a_whole_plate_despite_dropped_and_corrupted_replies()
    {
        // The seed fixes which replies fail. With 8, no command fails twice in a row.
        var options = new SimulatorOptions { Port = 0, Seed = 8, DropRate = 0.05, CorruptRate = 0.05 };
        await using var server = new SimulatorServer(options);
        server.Start();
        await using var client = new PlateReaderClient(
            new TcpTransport("127.0.0.1", server.Port), TimeSpan.FromMilliseconds(500));
        await client.ConnectAsync();

        PlateRun run = await client.ReadPlateAsync("tester", 450);

        Assert.Equal(Plate.Wells, run.Readings.Select(reading => reading.Well));
        Assert.Equal("SN0001", run.Instrument.Serial);
        Assert.True(server.DroppedReplies > 0);
        Assert.True(server.CorruptedReplies > 0);
    }

    [Fact]
    public async Task Same_seed_gives_the_same_plate()
    {
        PlateRun first = await ReadPlateAsync(seed: 7);
        PlateRun second = await ReadPlateAsync(seed: 7);

        Assert.Equal(
            first.Readings.Select(reading => reading.Absorbance),
            second.Readings.Select(reading => reading.Absorbance));
    }

    [Fact]
    public async Task Cancelling_a_plate_leaves_the_client_usable()
    {
        await using var server = new SimulatorServer(new SimulatorOptions { Port = 0 });
        server.Start();
        await using var client = new PlateReaderClient(new TcpTransport("127.0.0.1", server.Port));
        await client.ConnectAsync();
        using var cancellation = new CancellationTokenSource();
        var progress = new CancelAtWell("A5", cancellation);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => client.ReadPlateAsync("tester", 450, progress, cancellation.Token));

        Assert.Equal("IDLE", (await client.GetStatusAsync()).State);
    }

    [Fact]
    public async Task Connecting_to_a_closed_port_gives_a_connection_error()
    {
        int port;
        await using (var server = new SimulatorServer(new SimulatorOptions { Port = 0 }))
        {
            server.Start();
            port = server.Port;
        }

        await using var client = new PlateReaderClient(new TcpTransport("127.0.0.1", port));

        var error = await Assert.ThrowsAsync<InstrumentConnectionException>(() => client.ConnectAsync());
        Assert.IsType<SocketException>(error.InnerException);
    }

    [Theory]
    [InlineData("5,NOPE", "5,ERR,11,UNKNOWN_COMMAND")]
    [InlineData("5,WAVELENGTH,339", "5,ERR,12,BAD_PARAMETER")]
    [InlineData("5,WAVELENGTH", "5,ERR,12,BAD_PARAMETER")]
    [InlineData("5,READ,A13", "5,ERR,12,BAD_PARAMETER")]
    [InlineData("5,READ,A1", "5,ERR,13,NOT_READY")]
    [InlineData("0,IDN?", "0,ERR,10,BAD_CRC")]
    [InlineData("5,WAVELENGTH,750", "5,OK,WAVELENGTH,750")]
    public void Simulator_follows_the_protocol(string command, string expectedReply)
    {
        var instrument = new SimulatedInstrument(seed: 1);

        Assert.Equal(expectedReply, instrument.Handle(Frame.Encode(command).TrimEnd()));
    }

    [Fact]
    public void Simulator_reports_a_bad_checksum_with_sequence_0()
    {
        Assert.Equal("0,ERR,10,BAD_CRC", new SimulatedInstrument(seed: 1).Handle("5,IDN?*0000"));
    }

    [Fact]
    public void Reset_clears_the_wavelength()
    {
        var instrument = new SimulatedInstrument(seed: 1);
        instrument.Handle(Frame.Encode("1,WAVELENGTH,450").TrimEnd());
        instrument.Handle(Frame.Encode("2,RESET").TrimEnd());

        Assert.Equal("3,ERR,13,NOT_READY", instrument.Handle(Frame.Encode("3,READ,A1").TrimEnd()));
    }

    private static async Task<PlateRun> ReadPlateAsync(int seed)
    {
        await using var server = new SimulatorServer(new SimulatorOptions { Port = 0, Seed = seed });
        server.Start();
        await using var client = new PlateReaderClient(new TcpTransport("127.0.0.1", server.Port));
        await client.ConnectAsync();
        return await client.ReadPlateAsync("tester", 450);
    }

    private sealed class CancelAtWell(string well, CancellationTokenSource cancellation) : IProgress<Reading>
    {
        public void Report(Reading reading)
        {
            if (reading.Well == well)
            {
                cancellation.Cancel();
            }
        }
    }
}
