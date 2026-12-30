using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;

namespace LabInstrument.Core;

/// <summary>Turns a plate run into the text of a CSV, JSON or XML file.</summary>
public static class RunExporter
{
    private const string CsvHeader = "runId,well,wavelengthNm,absorbance,readAtUtc";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    public static string ToCsv(PlateRun run)
    {
        run.Validate();

        var csv = new StringBuilder();
        csv.Append(CsvHeader).Append("\r\n");
        foreach (Reading reading in run.Readings)
        {
            csv.AppendJoin(
                ',',
                run.RunId.ToString(),
                reading.Well,
                FormatWholeNumber(run.WavelengthNm),
                FormatAbsorbance(reading.Absorbance),
                FormatTime(reading.ReadAtUtc));
            csv.Append("\r\n");
        }

        return csv.ToString();
    }

    public static string ToJson(PlateRun run)
    {
        run.Validate();
        return JsonSerializer.Serialize(run, JsonOptions);
    }

    public static PlateRun FromJson(string json)
    {
        PlateRun run = JsonSerializer.Deserialize<PlateRun>(json, JsonOptions)
            ?? throw new InvalidPlateRunException("The file does not contain a run.");
        run.Validate();
        return run;
    }

    public static string ToXml(PlateRun run)
    {
        run.Validate();

        var root = new XElement("plateRun",
            new XAttribute("schemaVersion", FormatWholeNumber(run.SchemaVersion)),
            new XAttribute("runId", run.RunId.ToString()),
            new XElement("instrument",
                new XAttribute("model", run.Instrument.Model),
                new XAttribute("firmware", run.Instrument.Firmware),
                new XAttribute("serial", run.Instrument.Serial)),
            new XElement("operator", run.Operator),
            new XElement("wavelengthNm", FormatWholeNumber(run.WavelengthNm)),
            new XElement("startedAtUtc", FormatTime(run.StartedAtUtc)),
            new XElement("finishedAtUtc", FormatTime(run.FinishedAtUtc)),
            new XElement("readings",
                run.Readings.Select(reading => new XElement("reading",
                    new XAttribute("well", reading.Well),
                    new XAttribute("absorbance", FormatAbsorbance(reading.Absorbance)),
                    new XAttribute("readAtUtc", FormatTime(reading.ReadAtUtc))))));

        return $"<?xml version=\"1.0\" encoding=\"utf-8\"?>\n{root}\n";
    }

    private static string FormatWholeNumber(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string FormatAbsorbance(decimal value) => value.ToString("0.000", CultureInfo.InvariantCulture);

    private static string FormatTime(DateTime utc) =>
        utc.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
}
