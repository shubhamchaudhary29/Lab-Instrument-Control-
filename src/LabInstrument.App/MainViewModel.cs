using System.Globalization;
using System.IO;
using System.Windows.Input;
using LabInstrument.Core;
using Microsoft.Win32;

namespace LabInstrument.App;

public sealed class MainViewModel : ObservableObject
{
    private PlateReaderClient? _client;
    private CancellationTokenSource? _cancellation;
    private PlateRun? _run;

    private bool _useTcp = true;
    private IReadOnlyList<string> _serialPorts = [];
    private string? _selectedSerialPort;
    private string _identityText = "Not connected";
    private string _statusText = "";
    private string _message = "Connect to an instrument to start.";
    private bool _hasError;
    private bool _isBusy;
    private bool _isConnected;
    private int _wellsRead;

    public MainViewModel()
    {
        ConnectCommand = new AsyncCommand(ConnectAsync, () => CanEditConnection);
        DisconnectCommand = new AsyncCommand(DisconnectAsync, () => IsReady);
        RefreshPortsCommand = new AsyncCommand(RefreshPortsAsync, () => CanEditConnection);
        SetWavelengthCommand = new AsyncCommand(SetWavelengthAsync, () => IsReady);
        ReadPlateCommand = new AsyncCommand(ReadPlateAsync, () => IsReady);
        CancelCommand = new AsyncCommand(CancelAsync, () => IsBusy);
        ExportCommand = new AsyncCommand(ExportAsync, () => !IsBusy && _run is not null);

        RefreshPorts();
    }

    public ICommand ConnectCommand { get; }
    public ICommand DisconnectCommand { get; }
    public ICommand RefreshPortsCommand { get; }
    public ICommand SetWavelengthCommand { get; }
    public ICommand ReadPlateCommand { get; }
    public ICommand CancelCommand { get; }
    public ICommand ExportCommand { get; }

    public string Host { get; set; } = "127.0.0.1";
    public string Port { get; set; } = "5025";
    public string OperatorName { get; set; } = "operator";
    public string Wavelength { get; set; } = "450";

    public IReadOnlyList<WellViewModel> Wells { get; } =
        Plate.Wells.Select(name => new WellViewModel(name)).ToList();

    public bool UseTcp
    {
        get => _useTcp;
        set => SetProperty(ref _useTcp, value);
    }

    public IReadOnlyList<string> SerialPorts
    {
        get => _serialPorts;
        private set => SetProperty(ref _serialPorts, value);
    }

    public string? SelectedSerialPort
    {
        get => _selectedSerialPort;
        set => SetProperty(ref _selectedSerialPort, value);
    }

    public string IdentityText
    {
        get => _identityText;
        private set => SetProperty(ref _identityText, value);
    }

    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    public string Message
    {
        get => _message;
        private set => SetProperty(ref _message, value);
    }

    public bool HasError
    {
        get => _hasError;
        private set => SetProperty(ref _hasError, value);
    }

    public int WellsRead
    {
        get => _wellsRead;
        private set => SetProperty(ref _wellsRead, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            SetProperty(ref _isBusy, value);
            OnPropertyChanged(nameof(CanEditConnection));
            CommandManager.InvalidateRequerySuggested();
        }
    }

    public bool IsConnected
    {
        get => _isConnected;
        private set
        {
            SetProperty(ref _isConnected, value);
            OnPropertyChanged(nameof(CanEditConnection));
            CommandManager.InvalidateRequerySuggested();
        }
    }

    public bool CanEditConnection => !IsBusy && !IsConnected;

    private bool IsReady => !IsBusy && IsConnected;

    public Task ConnectAsync() => RunAsync("Connecting...", async cancellationToken =>
    {
        var client = new PlateReaderClient(CreateTransport());
        try
        {
            await client.ConnectAsync(cancellationToken);
            InstrumentIdentity identity = await client.GetIdentityAsync(cancellationToken);
            InstrumentStatus status = await client.GetStatusAsync(cancellationToken);

            IdentityText = $"{identity.Model}, firmware {identity.Firmware}, serial {identity.Serial}";
            ShowStatus(status);
        }
        catch
        {
            await client.DisposeAsync();
            throw;
        }

        _client = client;
        IsConnected = true;
        Message = "Connected.";
    });

    public Task SetWavelengthAsync() => RunAsync("Setting the wavelength...", async cancellationToken =>
    {
        int wavelength = ParseWavelength();
        await Client.SetWavelengthAsync(wavelength, cancellationToken);
        ShowStatus(await Client.GetStatusAsync(cancellationToken));
        Message = $"Wavelength set to {wavelength} nm.";
    });

    public Task ReadPlateAsync() => RunAsync("Reading the plate...", async cancellationToken =>
    {
        int wavelength = ParseWavelength();
        if (string.IsNullOrWhiteSpace(OperatorName))
        {
            throw new FormatException("Enter the operator's name.");
        }

        ClearPlate();
        var progress = new Progress<Reading>(ShowReading);
        _run = await Client.ReadPlateAsync(OperatorName.Trim(), wavelength, progress, cancellationToken);
        ShowStatus(await Client.GetStatusAsync(cancellationToken));
        Message = $"Read {_run.Readings.Count} wells at {wavelength} nm.";
    });

    public async Task DisconnectAsync()
    {
        _cancellation?.Cancel();
        if (_client is not null)
        {
            await _client.DisposeAsync();
            _client = null;
        }

        IsConnected = false;
        IdentityText = "Not connected";
        StatusText = "";
        Message = "Disconnected.";
    }

    private PlateReaderClient Client =>
        _client ?? throw new InstrumentConnectionException("The instrument is not connected.");

    private Task CancelAsync()
    {
        _cancellation?.Cancel();
        return Task.CompletedTask;
    }

    private Task ExportAsync()
    {
        PlateRun? run = _run;
        var dialog = new SaveFileDialog
        {
            Filter = "CSV file|*.csv|JSON file|*.json|XML file|*.xml",
            FileName = "plate-run"
        };
        if (run is null || dialog.ShowDialog() != true)
        {
            return Task.CompletedTask;
        }

        return RunAsync("Saving...", async cancellationToken =>
        {
            string text = Path.GetExtension(dialog.FileName).ToLowerInvariant() switch
            {
                ".csv" => RunExporter.ToCsv(run),
                ".json" => RunExporter.ToJson(run),
                ".xml" => RunExporter.ToXml(run),
                _ => throw new FormatException("The file name must end in .csv, .json or .xml.")
            };
            await File.WriteAllTextAsync(dialog.FileName, text, cancellationToken);
            Message = $"Saved {dialog.FileName}";
        });
    }

    /// <summary>Runs one action at a time and turns every expected error into a message.</summary>
    private async Task RunAsync(string startMessage, Func<CancellationToken, Task> action)
    {
        using var cancellation = new CancellationTokenSource();
        _cancellation = cancellation;
        IsBusy = true;
        HasError = false;
        Message = startMessage;

        try
        {
            await action(cancellation.Token);
        }
        catch (OperationCanceledException)
        {
            Message = "Cancelled.";
        }
        catch (InstrumentConnectionException ex)
        {
            await DisconnectAsync();
            ShowError(ex);
        }
        catch (Exception ex) when (ex is InstrumentException or InvalidPlateRunException
            or FormatException or IOException or UnauthorizedAccessException)
        {
            ShowError(ex);
        }
        finally
        {
            _cancellation = null;
            IsBusy = false;
        }
    }

    private ITransport CreateTransport()
    {
        if (!UseTcp)
        {
            return new SerialTransport(SelectedSerialPort ?? throw new FormatException("Choose a serial port."));
        }

        if (string.IsNullOrWhiteSpace(Host))
        {
            throw new FormatException("Enter the host name.");
        }

        return new TcpTransport(Host.Trim(), ParseNumber(Port, "The TCP port must be a whole number."));
    }

    private int ParseWavelength() => ParseNumber(Wavelength, "The wavelength must be a whole number.");

    private static int ParseNumber(string text, string errorMessage) =>
        int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int value)
            ? value
            : throw new FormatException(errorMessage);

    private Task RefreshPortsAsync()
    {
        RefreshPorts();
        return Task.CompletedTask;
    }

    private void RefreshPorts()
    {
        SerialPorts = SerialTransport.GetPortNames();
        SelectedSerialPort = SerialPorts.FirstOrDefault();
    }

    private void ClearPlate()
    {
        _run = null;
        WellsRead = 0;
        foreach (WellViewModel well in Wells)
        {
            well.Absorbance = null;
        }
    }

    private void ShowReading(Reading reading)
    {
        Wells.First(well => well.Name == reading.Well).Absorbance = reading.Absorbance;
        WellsRead++;
    }

    private void ShowStatus(InstrumentStatus status)
    {
        string temperature = status.TemperatureC.ToString("0.0", CultureInfo.InvariantCulture);
        StatusText = $"{status.State}, {temperature} °C";
    }

    private void ShowError(Exception ex)
    {
        HasError = true;
        Message = ex.Message;
    }
}
