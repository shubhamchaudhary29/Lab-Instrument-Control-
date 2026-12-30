using System.Diagnostics.CodeAnalysis;

namespace LabInstrument.Core;

public sealed record Reading(string Well, decimal Absorbance, DateTime ReadAtUtc);

/// <summary>One measurement of a plate. The property names match docs/RUN_FORMAT.md.</summary>
public sealed record PlateRun(
    int SchemaVersion,
    Guid RunId,
    InstrumentIdentity Instrument,
    string Operator,
    int WavelengthNm,
    DateTime StartedAtUtc,
    DateTime FinishedAtUtc,
    IReadOnlyList<Reading> Readings)
{
    public const int CurrentSchemaVersion = 1;

    /// <summary>Throws if the run breaks a rule. Fields can be null when it was loaded from JSON.</summary>
    public void Validate()
    {
        Require(SchemaVersion == CurrentSchemaVersion, $"Schema version {SchemaVersion} is not supported.");
        Require(RunId != Guid.Empty, "The run has no ID.");
        Require(Instrument is not null, "The run has no instrument.");
        Require(!string.IsNullOrWhiteSpace(Operator), "The operator name is missing.");
        Require(!Operator.Any(char.IsControl), "The operator name contains control characters.");
        Require(Plate.IsWavelength(WavelengthNm), $"{WavelengthNm} nm is outside the instrument's range.");
        Require(StartedAtUtc.Kind == DateTimeKind.Utc, "The start time is not in UTC.");
        Require(FinishedAtUtc.Kind == DateTimeKind.Utc, "The finish time is not in UTC.");
        Require(FinishedAtUtc >= StartedAtUtc, "The run finishes before it starts.");
        Require(Readings is { Count: > 0 }, "The run has no readings.");

        var seenWells = new HashSet<string>();
        foreach (Reading reading in Readings)
        {
            Require(Plate.IsWell(reading.Well), $"'{reading.Well}' is not a well.");
            Require(seenWells.Add(reading.Well), $"Well {reading.Well} appears more than once.");
            Require(Plate.IsAbsorbance(reading.Absorbance), $"Well {reading.Well} has an invalid absorbance.");
            Require(reading.ReadAtUtc.Kind == DateTimeKind.Utc, $"Well {reading.Well} has a time that is not in UTC.");
        }
    }

    private static void Require([DoesNotReturnIf(false)] bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidPlateRunException(message);
        }
    }
}
