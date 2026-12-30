using System.Globalization;

namespace LabInstrument.Core;

/// <summary>The driver: sends commands, matches replies, retries, and turns errors into exceptions.</summary>
public sealed class PlateReaderClient : IAsyncDisposable
{
    public static readonly TimeSpan DefaultReplyTimeout = TimeSpan.FromSeconds(2);

    private const int MaxAttempts = 3;
    private const int MaxSequence = 999;

    private readonly ITransport _transport;
    private readonly TimeSpan _replyTimeout;
    private readonly SemaphoreSlim _oneCommandAtATime = new(1, 1);
    private int _lastSequence;

    public PlateReaderClient(ITransport transport, TimeSpan? replyTimeout = null)
    {
        _transport = transport;
        _replyTimeout = replyTimeout ?? DefaultReplyTimeout;
    }

    public Task ConnectAsync(CancellationToken cancellationToken = default) =>
        _transport.ConnectAsync(cancellationToken);

    public async Task<InstrumentIdentity> GetIdentityAsync(CancellationToken cancellationToken = default)
    {
        string[] values = await SendAsync("IDN?", "IDN", valueCount: 3, cancellationToken);
        return new InstrumentIdentity(values[0], values[1], values[2]);
    }

    public async Task<InstrumentStatus> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        string[] values = await SendAsync("STATUS?", "STATUS", valueCount: 2, cancellationToken);
        return new InstrumentStatus(values[0], ParseDecimal(values[1]));
    }

    public async Task SetWavelengthAsync(int wavelengthNm, CancellationToken cancellationToken = default)
    {
        string wavelength = wavelengthNm.ToString(CultureInfo.InvariantCulture);
        string[] values = await SendAsync($"WAVELENGTH,{wavelength}", "WAVELENGTH", valueCount: 1, cancellationToken);
        RequireEcho(values[0], wavelength);
    }

    public async Task<decimal> ReadWellAsync(string well, CancellationToken cancellationToken = default)
    {
        string[] values = await SendAsync($"READ,{well}", "READ", valueCount: 2, cancellationToken);
        RequireEcho(values[0], well);

        decimal absorbance = ParseDecimal(values[1]);
        if (!Plate.IsAbsorbance(absorbance))
        {
            throw new UnexpectedReplyException($"Absorbance {values[1]} is outside the instrument's range.");
        }

        return absorbance;
    }

    public Task ResetAsync(CancellationToken cancellationToken = default) =>
        SendAsync("RESET", "RESET", valueCount: 0, cancellationToken);

    /// <summary>Sets the wavelength, reads all 96 wells and returns a checked run.</summary>
    public async Task<PlateRun> ReadPlateAsync(
        string operatorName,
        int wavelengthNm,
        IProgress<Reading>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operatorName);

        InstrumentIdentity identity = await GetIdentityAsync(cancellationToken);
        await SetWavelengthAsync(wavelengthNm, cancellationToken);

        DateTime startedAt = UtcNowInWholeSeconds();
        var readings = new List<Reading>();
        foreach (string well in Plate.Wells)
        {
            decimal absorbance = await ReadWellAsync(well, cancellationToken);
            var reading = new Reading(well, absorbance, UtcNowInWholeSeconds());
            readings.Add(reading);
            progress?.Report(reading);
        }

        var run = new PlateRun(
            PlateRun.CurrentSchemaVersion,
            Guid.NewGuid(),
            identity,
            operatorName,
            wavelengthNm,
            startedAt,
            UtcNowInWholeSeconds(),
            readings);
        run.Validate();
        return run;
    }

    public ValueTask DisposeAsync() => _transport.DisposeAsync();

    /// <summary>Sends one command and returns the values that follow OK and the reply name.</summary>
    private async Task<string[]> SendAsync(
        string command, string replyName, int valueCount, CancellationToken cancellationToken)
    {
        await _oneCommandAtATime.WaitAsync(cancellationToken);
        try
        {
            string sequence = NextSequence();
            string[] fields = await SendWithRetriesAsync(sequence, $"{sequence},{command}", cancellationToken);

            bool isExpected = fields.Length == 3 + valueCount && fields[1] == "OK" && fields[2] == replyName;
            if (!isExpected)
            {
                throw new UnexpectedReplyException($"Unexpected reply to {command}: {string.Join(',', fields)}");
            }

            return fields[3..];
        }
        finally
        {
            _oneCommandAtATime.Release();
        }
    }

    private async Task<string[]> SendWithRetriesAsync(
        string sequence, string payload, CancellationToken cancellationToken)
    {
        string frame = Frame.Encode(payload);

        for (int attempt = 1; ; attempt++)
        {
            await _transport.WriteAsync(frame, cancellationToken);
            try
            {
                return await ReadReplyAsync(sequence, cancellationToken);
            }
            catch (InstrumentException ex) when (attempt < MaxAttempts && IsWorthRetrying(ex))
            {
                // The loop sends the same frame again.
            }
        }
    }

    private async Task<string[]> ReadReplyAsync(string sequence, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_replyTimeout);

        try
        {
            while (true)
            {
                string line = await _transport.ReadLineAsync(timeout.Token);
                string[] fields = Frame.Decode(line).Split(',');

                InstrumentErrorException? error = ParseError(fields);

                // BAD_CRC comes with sequence 0, because the instrument could not read ours.
                bool isBadCrcReport = fields[0] == "0" && error?.Code == ErrorCodes.BadCrc;
                if (fields[0] != sequence && !isBadCrcReport)
                {
                    continue;
                }

                return error is null ? fields : throw error;
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new InstrumentTimeoutException("The instrument did not answer in time.");
        }
    }

    private static InstrumentErrorException? ParseError(string[] fields)
    {
        bool isError = fields.Length == 4 && fields[1] == "ERR";
        return isError && int.TryParse(fields[2], NumberStyles.None, CultureInfo.InvariantCulture, out int code)
            ? new InstrumentErrorException(code, fields[3])
            : null;
    }

    private static bool IsWorthRetrying(InstrumentException ex) =>
        ex is InstrumentTimeoutException or FrameException
            or InstrumentErrorException { Code: ErrorCodes.BadCrc };

    private string NextSequence()
    {
        _lastSequence = _lastSequence == MaxSequence ? 1 : _lastSequence + 1;
        return _lastSequence.ToString(CultureInfo.InvariantCulture);
    }

    private static void RequireEcho(string received, string sent)
    {
        if (received != sent)
        {
            throw new UnexpectedReplyException($"The instrument answered for '{received}' instead of '{sent}'.");
        }
    }

    private static decimal ParseDecimal(string text)
    {
        const NumberStyles style = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint;
        return decimal.TryParse(text, style, CultureInfo.InvariantCulture, out decimal value)
            ? value
            : throw new UnexpectedReplyException($"'{text}' is not a number.");
    }

    // Whole seconds keep the timestamps in all three file formats identical.
    private static DateTime UtcNowInWholeSeconds()
    {
        DateTime now = DateTime.UtcNow;
        return new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute, now.Second, DateTimeKind.Utc);
    }
}
