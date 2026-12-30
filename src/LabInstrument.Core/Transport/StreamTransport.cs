using System.Net.Sockets;
using System.Text;
using System.Threading.Channels;

namespace LabInstrument.Core;

/// <summary>
/// The part that serial and TCP share. One background loop reads bytes and queues complete lines,
/// so cancelling a wait never loses half a line. It also works for serial ports, where a read
/// that has started cannot be cancelled.
/// </summary>
public abstract class StreamTransport : ITransport
{
    private readonly Channel<string> _lines = Channel.CreateUnbounded<string>();
    private Stream? _stream;

    protected abstract string Name { get; }

    protected abstract Task<Stream> OpenAsync(CancellationToken cancellationToken);

    protected abstract void Close();

    public async Task ConnectAsync(CancellationToken cancellationToken)
    {
        try
        {
            Stream stream = await OpenAsync(cancellationToken);
            _stream = stream;
            _ = Task.Run(() => ReadLinesAsync(stream), CancellationToken.None);
        }
        catch (Exception ex) when (IsConnectionFailure(ex))
        {
            throw new InstrumentConnectionException($"Could not connect to {Name}. {ex.Message}", ex);
        }
    }

    public async Task WriteAsync(string frame, CancellationToken cancellationToken)
    {
        if (_stream is null)
        {
            throw new InstrumentConnectionException("The instrument is not connected.");
        }

        try
        {
            await _stream.WriteAsync(Encoding.ASCII.GetBytes(frame), cancellationToken);
        }
        catch (Exception ex) when (IsConnectionFailure(ex))
        {
            throw new InstrumentConnectionException($"The connection to {Name} was lost.", ex);
        }
    }

    public async Task<string> ReadLineAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await _lines.Reader.ReadAsync(cancellationToken);
        }
        catch (ChannelClosedException ex)
        {
            throw new InstrumentConnectionException($"The connection to {Name} was lost.", ex);
        }
    }

    public ValueTask DisposeAsync()
    {
        Close();
        GC.SuppressFinalize(this);
        return ValueTask.CompletedTask;
    }

    private async Task ReadLinesAsync(Stream stream)
    {
        var buffer = new byte[256];
        var line = new StringBuilder();

        try
        {
            int count;
            while ((count = await stream.ReadAsync(buffer)) > 0)
            {
                foreach (char character in Encoding.ASCII.GetString(buffer, 0, count))
                {
                    if (character == '\n')
                    {
                        _lines.Writer.TryWrite(line.ToString().TrimEnd('\r'));
                        line.Clear();
                    }
                    else if (line.Length < Frame.MaxLength)
                    {
                        line.Append(character);
                    }
                }
            }
        }
        catch (Exception ex) when (IsConnectionFailure(ex) || ex is OperationCanceledException)
        {
            // Completing the queue below tells the waiting reader that the connection is gone.
        }
        finally
        {
            _lines.Writer.TryComplete();
        }
    }

    // InvalidOperationException includes ObjectDisposedException, which a closed port or socket throws.
    private static bool IsConnectionFailure(Exception ex) =>
        ex is IOException or SocketException or UnauthorizedAccessException
            or InvalidOperationException or ArgumentException;
}
