namespace LabInstrument.Core;

/// <summary>Moves whole lines to and from the instrument. It knows nothing about commands.</summary>
public interface ITransport : IAsyncDisposable
{
    Task ConnectAsync(CancellationToken cancellationToken);

    Task WriteAsync(string frame, CancellationToken cancellationToken);

    /// <summary>Returns the next line without its line ending.</summary>
    Task<string> ReadLineAsync(CancellationToken cancellationToken);
}
