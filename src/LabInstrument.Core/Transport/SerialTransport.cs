using System.IO.Ports;

namespace LabInstrument.Core;

public sealed class SerialTransport : StreamTransport
{
    private const int BaudRate = 115200;

    private readonly SerialPort _port;

    public SerialTransport(string portName)
    {
        // DTR is needed by boards with native USB. It restarts an Uno, and the client's
        // retries cover the short time the board needs to start.
        _port = new SerialPort(portName, BaudRate, Parity.None, dataBits: 8, StopBits.One)
        {
            DtrEnable = true
        };
    }

    public static string[] GetPortNames() => SerialPort.GetPortNames();

    protected override string Name => _port.PortName;

    protected override async Task<Stream> OpenAsync(CancellationToken cancellationToken)
    {
        await Task.Run(_port.Open, cancellationToken);
        return _port.BaseStream;
    }

    protected override void Close() => _port.Dispose();
}
