using System.Net.Sockets;

namespace LabInstrument.Core;

public sealed class TcpTransport : StreamTransport
{
    private readonly string _host;
    private readonly int _port;
    private readonly TcpClient _client = new() { NoDelay = true };

    public TcpTransport(string host, int port)
    {
        _host = host;
        _port = port;
    }

    protected override string Name => $"{_host}:{_port}";

    protected override async Task<Stream> OpenAsync(CancellationToken cancellationToken)
    {
        await _client.ConnectAsync(_host, _port, cancellationToken);
        return _client.GetStream();
    }

    protected override void Close() => _client.Dispose();
}
