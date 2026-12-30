using System.Net;
using System.Net.Sockets;
using System.Text;
using LabInstrument.Core;

namespace LabInstrument.Simulator;

/// <summary>Serves the simulated instrument over TCP, one client at a time.</summary>
public sealed class SimulatorServer : IAsyncDisposable
{
    private readonly SimulatorOptions _options;
    private readonly SimulatedInstrument _instrument;
    private readonly Random _faultRandom;
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _stop = new();
    private Task _acceptLoop = Task.CompletedTask;

    public SimulatorServer(SimulatorOptions options)
    {
        _options = options;
        _instrument = new SimulatedInstrument(options.Seed);
        _faultRandom = new Random(options.Seed);
        _listener = new TcpListener(IPAddress.Loopback, options.Port);
    }

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    public int DroppedReplies { get; private set; }

    public int CorruptedReplies { get; private set; }

    public void Start()
    {
        _listener.Start();
        _acceptLoop = Task.Run(() => AcceptClientsAsync(_stop.Token));
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        await _acceptLoop;
        _listener.Stop();
        _stop.Dispose();
    }

    private async Task AcceptClientsAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                using TcpClient client = await _listener.AcceptTcpClientAsync(cancellationToken);
                client.NoDelay = true;
                await ServeClientAsync(client.GetStream(), cancellationToken);
            }
            catch (Exception ex) when (ex is IOException or SocketException)
            {
                // The client went away. Wait for the next one.
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private async Task ServeClientAsync(Stream stream, CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(stream, Encoding.ASCII);

        while (await reader.ReadLineAsync(cancellationToken) is string line)
        {
            string frame = Frame.Encode(_instrument.Handle(line));

            double roll = _faultRandom.NextDouble();
            if (roll < _options.DropRate)
            {
                DroppedReplies++;
                continue;
            }

            if (roll < _options.DropRate + _options.CorruptRate)
            {
                CorruptedReplies++;
                frame = CorruptOneCharacter(frame);
            }

            await stream.WriteAsync(Encoding.ASCII.GetBytes(frame), cancellationToken);
        }
    }

    private static string CorruptOneCharacter(string frame)
    {
        char[] characters = frame.ToCharArray();
        int middle = characters.Length / 2;
        characters[middle] = characters[middle] == '#' ? '%' : '#';
        return new string(characters);
    }
}
