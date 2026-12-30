using System.Globalization;
using System.Xml.Linq;
using LabInstrument.Core;

namespace LabInstrument.Tests;

public class RunExporterTests
{
    private static readonly DateTime Start = new(2026, 12, 30, 6, 0, 0, DateTimeKind.Utc);

    private static readonly PlateRun Run = new(
        SchemaVersion: 1,
        RunId: Guid.Parse("8c1f0b1e-3f0e-4a8e-9a53-0d6d3f0f2a11"),
        Instrument: new InstrumentIdentity("PR-96", "1.0", "SN0001"),
        Operator: "shubham",
        WavelengthNm: 450,
        StartedAtUtc: Start,
        FinishedAtUtc: Start.AddSeconds(12),
        Readings: [new Reading("A1", 0.532m, Start.AddSeconds(1)), new Reading("A2", 1.5m, Start.AddSeconds(2))]);

    [Fact]
    public void Csv_has_the_documented_header_and_rows()
    {
        string[] lines = RunExporter.ToCsv(Run).Split("\r\n");

        Assert.Equal("runId,well,wavelengthNm,absorbance,readAtUtc", lines[0]);
        Assert.Equal("8c1f0b1e-3f0e-4a8e-9a53-0d6d3f0f2a11,A1,450,0.532,2026-12-30T06:00:01Z", lines[1]);
        Assert.Equal("8c1f0b1e-3f0e-4a8e-9a53-0d6d3f0f2a11,A2,450,1.500,2026-12-30T06:00:02Z", lines[2]);
    }

    [Fact]
    public void Json_can_be_loaded_again()
    {
        PlateRun loaded = RunExporter.FromJson(RunExporter.ToJson(Run));

        Assert.Equal(Run.Readings, loaded.Readings);
        Assert.Equal(Run, loaded with { Readings = Run.Readings });
    }

    [Fact]
    public void Json_uses_the_documented_names_and_times()
    {
        string json = RunExporter.ToJson(Run);

        Assert.Contains("\"schemaVersion\": 1", json);
        Assert.Contains("\"absorbance\": 0.532", json);
        Assert.Contains("\"startedAtUtc\": \"2026-12-30T06:00:00Z\"", json);
    }

    [Fact]
    public void Xml_contains_the_same_values()
    {
        XElement root = XDocument.Parse(RunExporter.ToXml(Run)).Root!;

        Assert.Equal("plateRun", root.Name.LocalName);
        Assert.Equal("1", root.Attribute("schemaVersion")?.Value);
        Assert.Equal("SN0001", root.Element("instrument")?.Attribute("serial")?.Value);
        Assert.Equal("shubham", root.Element("operator")?.Value);
        Assert.Equal("2026-12-30T06:00:12Z", root.Element("finishedAtUtc")?.Value);
        Assert.Equal(new[] { "0.532", "1.500" }, root.Descendants("reading").Select(r => r.Attribute("absorbance")!.Value));
    }

    [Fact]
    public void Output_does_not_depend_on_the_computer_language()
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        string csv = RunExporter.ToCsv(Run);
        string json = RunExporter.ToJson(Run);
        string xml = RunExporter.ToXml(Run);
        try
        {
            // German writes 0,532 instead of 0.532.
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");

            Assert.Equal(csv, RunExporter.ToCsv(Run));
            Assert.Equal(json, RunExporter.ToJson(Run));
            Assert.Equal(xml, RunExporter.ToXml(Run));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Fact]
    public void A_run_with_the_same_well_twice_is_rejected()
    {
        PlateRun run = Run with { Readings = [Run.Readings[0], Run.Readings[0]] };

        Assert.Throws<InvalidPlateRunException>(() => RunExporter.ToCsv(run));
    }

    [Fact]
    public void An_absorbance_above_4_is_rejected()
    {
        PlateRun run = Run with { Readings = [new Reading("A1", 4.001m, Start)] };

        Assert.Throws<InvalidPlateRunException>(() => run.Validate());
    }
}
