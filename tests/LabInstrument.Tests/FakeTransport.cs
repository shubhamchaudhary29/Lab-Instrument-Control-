using System.Threading.Channels;
using LabInstrument.Core;

namespace LabInstrument.Tests;

/// <summary>Each frame that is written releases the next prepared group of reply lines.</summary>
internal sealed class FakeTransport : ITransport
{
    private readonly Queue<string[]> _replies = new();
    private readonly Channel<string> _lines = Channel.CreateUnbounded<string>();

    public List<string> SentFrames { get; } = [];

    /// <summary>Prepares the answer to one frame. No arguments means no answer.</summary>
    public void AddReply(params string[] lines) => _replies.Enqueue(lines);

    public Task ConnectAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task WriteAsync(string frame, CancellationToken cancellationToken)
    {
        SentFrames.Add(frame);
        if (_replies.TryDequeue(out string[]? lines))
        {
            foreach (string line in lines)
            {
                _lines.Writer.TryWrite(line);
            }
        }

        return Task.CompletedTask;
    }

    public Task<string> ReadLineAsync(CancellationToken cancellationToken) =>
        _lines.Reader.ReadAsync(cancellationToken).AsTask();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
