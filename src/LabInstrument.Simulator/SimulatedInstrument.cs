using System.Globalization;
using LabInstrument.Core;

namespace LabInstrument.Simulator;

/// <summary>The instrument itself: takes one received line and returns the reply payload.</summary>
public sealed class SimulatedInstrument
{
    private const string BadFrameReply = "0,ERR,10,BAD_CRC";

    private readonly Dictionary<string, double> _peakAbsorbances;
    private int? _wavelengthNm;

    public SimulatedInstrument(int seed)
    {
        var random = new Random(seed);
        _peakAbsorbances = Plate.Wells.ToDictionary(well => well, well => CreatePeakAbsorbance(well, random));
    }

    public string Handle(string line)
    {
        string[] fields;
        try
        {
            fields = Frame.Decode(line).Split(',');
        }
        catch (FrameException)
        {
            return BadFrameReply;
        }

        string sequence = fields[0];
        if (!TryParseWholeNumber(sequence, out int number) || number is < 1 or > 999)
        {
            return BadFrameReply;
        }

        string command = fields.Length > 1 ? fields[1] : "";
        string[] parameters = fields.Skip(2).ToArray();
        string result = command switch
        {
            "IDN?" => parameters.Length == 0 ? "OK,IDN,PR-96,1.0,SN0001" : Error(ErrorCodes.BadParameter),
            "STATUS?" => parameters.Length == 0 ? "OK,STATUS,IDLE,24.5" : Error(ErrorCodes.BadParameter),
            "WAVELENGTH" => SetWavelength(parameters),
            "READ" => Read(parameters),
            "RESET" => Reset(parameters),
            _ => Error(ErrorCodes.UnknownCommand)
        };

        return $"{sequence},{result}";
    }

    private string SetWavelength(string[] parameters)
    {
        if (parameters.Length != 1
            || !TryParseWholeNumber(parameters[0], out int nm)
            || !Plate.IsWavelength(nm))
        {
            return Error(ErrorCodes.BadParameter);
        }

        _wavelengthNm = nm;
        return $"OK,WAVELENGTH,{parameters[0]}";
    }

    private string Read(string[] parameters)
    {
        if (parameters.Length != 1 || !Plate.IsWell(parameters[0]))
        {
            return Error(ErrorCodes.BadParameter);
        }

        if (_wavelengthNm is not int wavelengthNm)
        {
            return Error(ErrorCodes.NotReady);
        }

        // The dye absorbs most at 450 nm and less on both sides.
        double distance = (wavelengthNm - 450) / 100.0;
        double absorbance = _peakAbsorbances[parameters[0]] * Math.Exp(-distance * distance);
        return $"OK,READ,{parameters[0]},{absorbance.ToString("0.000", CultureInfo.InvariantCulture)}";
    }

    private string Reset(string[] parameters)
    {
        if (parameters.Length != 0)
        {
            return Error(ErrorCodes.BadParameter);
        }

        _wavelengthNm = null;
        return "OK,RESET";
    }

    /// <summary>A dilution series: strong signal in column 1, almost none in column 12, small random variation.</summary>
    private static double CreatePeakAbsorbance(string well, Random random)
    {
        int column = int.Parse(well[1..], CultureInfo.InvariantCulture);
        double signal = 2.4 / (1 + Math.Pow(2, column - 5));
        double variation = 0.95 + 0.10 * random.NextDouble();
        return 0.05 + signal * variation;
    }

    private static bool TryParseWholeNumber(string text, out int value) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);

    private static string Error(int code)
    {
        string name = code switch
        {
            ErrorCodes.UnknownCommand => "UNKNOWN_COMMAND",
            ErrorCodes.BadParameter => "BAD_PARAMETER",
            ErrorCodes.NotReady => "NOT_READY",
            _ => "HARDWARE"
        };
        return $"ERR,{code},{name}";
    }
}
