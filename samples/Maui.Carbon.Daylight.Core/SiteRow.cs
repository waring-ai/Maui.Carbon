using System.ComponentModel;

namespace Maui.Carbon.Daylight;

public sealed class SiteRow(Station station) : INotifyPropertyChanged
{
    public Station Station { get; } = station;
    public double Power { get; private set; }
    public double Gap { get; private set; }
    public string Condition { get; private set; } = "";
    public event PropertyChangedEventHandler? PropertyChanged;

    public void Update(Portfolio fleet)
    {
        var reading = fleet.Read(Station, fleet.Minute);
        Power = Math.Round(reading.Actual);
        Gap = Math.Round(reading.Actual - reading.Forecast);
        Condition = fleet.Fault(Station, fleet.Minute) ? "Derated" : "Nominal";
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
    }
}
