using System.Globalization;
using System.Windows.Media;

namespace LabInstrument.App;

/// <summary>One cell of the plate grid.</summary>
public sealed class WellViewModel : ObservableObject
{
    private const double DarkestAbsorbance = 2.5;

    private static readonly Color LowColor = Color.FromRgb(0xFF, 0xF8, 0xE1);
    private static readonly Color HighColor = Color.FromRgb(0xB3, 0x47, 0x00);

    private decimal? _absorbance;

    public WellViewModel(string name)
    {
        Name = name;
    }

    public string Name { get; }

    public decimal? Absorbance
    {
        get => _absorbance;
        set
        {
            SetProperty(ref _absorbance, value);
            OnPropertyChanged(nameof(Text));
            OnPropertyChanged(nameof(Background));
            OnPropertyChanged(nameof(Foreground));
        }
    }

    public string Text => Absorbance?.ToString("0.000", CultureInfo.InvariantCulture) ?? "-";

    public Brush Background => Absorbance is null
        ? Brushes.WhiteSmoke
        : new SolidColorBrush(Color.FromRgb(
            Blend(LowColor.R, HighColor.R),
            Blend(LowColor.G, HighColor.G),
            Blend(LowColor.B, HighColor.B)));

    public Brush Foreground => Level > 0.6 ? Brushes.White : Brushes.Black;

    /// <summary>0 for no absorbance, 1 for the darkest colour.</summary>
    private double Level => Math.Min(1, (double)(Absorbance ?? 0) / DarkestAbsorbance);

    private byte Blend(byte low, byte high) => (byte)(low + (high - low) * Level);
}
