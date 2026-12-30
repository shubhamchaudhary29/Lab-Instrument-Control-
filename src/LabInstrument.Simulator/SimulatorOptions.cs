using System.Globalization;

namespace LabInstrument.Simulator;

public sealed record SimulatorOptions
{
    /// <summary>Port 0 lets the operating system choose a free port.</summary>
    public int Port { get; init; } = 5025;

    public int Seed { get; init; } = 1;

    /// <summary>Share of replies that are not sent, 0 to 1.</summary>
    public double DropRate { get; init; }

    /// <summary>Share of replies that are sent with one wrong character, 0 to 1.</summary>
    public double CorruptRate { get; init; }

    public static SimulatorOptions Parse(string[] args)
    {
        var options = new SimulatorOptions();

        for (int i = 0; i < args.Length; i += 2)
        {
            string name = args[i];
            string value = i + 1 < args.Length
                ? args[i + 1]
                : throw new FormatException($"{name} needs a value.");

            options = name switch
            {
                "--port" => options with { Port = ParsePort(value) },
                "--seed" => options with { Seed = int.Parse(value, CultureInfo.InvariantCulture) },
                "--drop-rate" => options with { DropRate = ParseRate(value) },
                "--corrupt-rate" => options with { CorruptRate = ParseRate(value) },
                _ => throw new FormatException($"Unknown option {name}.")
            };
        }

        return options;
    }

    private static int ParsePort(string text)
    {
        int port = int.Parse(text, CultureInfo.InvariantCulture);
        return port is >= 0 and <= 65535 ? port : throw new FormatException("The port must be 0 to 65535.");
    }

    private static double ParseRate(string text)
    {
        double rate = double.Parse(text, CultureInfo.InvariantCulture);
        return rate is >= 0 and <= 1 ? rate : throw new FormatException("A rate must be between 0 and 1.");
    }
}
