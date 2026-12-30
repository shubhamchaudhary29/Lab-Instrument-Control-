namespace LabInstrument.Core;

/// <summary>The fixed facts of a 96-well plate and of this reader.</summary>
public static class Plate
{
    public const int MinWavelengthNm = 340;
    public const int MaxWavelengthNm = 750;
    public const decimal MaxAbsorbance = 4.000m;

    /// <summary>A1 to A12, then B1 to B12, up to H12.</summary>
    public static IReadOnlyList<string> Wells { get; } =
        (from row in "ABCDEFGH"
         from column in Enumerable.Range(1, 12)
         select $"{row}{column}").ToArray();

    public static bool IsWell(string? name) => name is not null && Wells.Contains(name);

    public static bool IsWavelength(int nm) => nm is >= MinWavelengthNm and <= MaxWavelengthNm;

    public static bool IsAbsorbance(decimal value) =>
        value is >= 0m and <= MaxAbsorbance && decimal.Round(value, 3) == value;
}
