namespace LabInstrument.Core;

public sealed record InstrumentIdentity(string Model, string Firmware, string Serial);

public sealed record InstrumentStatus(string State, decimal TemperatureC);
