using System.ComponentModel;

namespace Maui.Carbon.Daylight;

/// <summary>
/// One live inverter in the matrix. <see cref="Update"/> raises a change only for the values that moved, so a bound
/// cell rebinds only when its own value changes.
/// </summary>
public sealed class InverterRow(Station site, int array, int inverter) : INotifyPropertyChanged
{
    public Station Site { get; } = site;
    public int Array { get; } = array;
    public int Inverter { get; } = inverter;
    public string Key { get; } = $"{site.Id}:{array}:{inverter}";
    public string Name { get; } = $"{site.Name} · A{array + 1}.{inverter + 1}";
    public string Equipment => $"A{Array + 1}.{Inverter + 1}";
    public double Output { get; private set; }
    public double Load { get; private set; }
    public double Temperature { get; private set; }
    public double Efficiency { get; private set; }
    public string Status { get; private set; } = "Nominal";
    public AlarmSeverity? Severity { get; private set; }
    public int Updates { get; private set; }
    public event PropertyChangedEventHandler? PropertyChanged;

    public void Update(Portfolio fleet)
    {
        int minute = fleet.Minute;
        var reading = fleet.Read(Site, minute, Array, Inverter);
        var alarm = fleet.AlarmAt(Site, Array, Inverter, minute);
        Set(nameof(Output), Output, Math.Round(reading.Actual, 1), v => Output = v);
        Set(nameof(Load), Load, Math.Round(Math.Clamp(reading.Actual / (Site.Capacity / 64d), 0, 1), 3), v => Load = v);
        Set(nameof(Temperature), Temperature, Math.Round(fleet.Temperature(Site, Array, Inverter, minute), 1), v => Temperature = v);
        Set(nameof(Efficiency), Efficiency, Math.Round(fleet.Efficiency(Site, Array, Inverter, minute), 1), v => Efficiency = v);
        Set(nameof(Status), Status, alarm?.Message ?? (reading.Forecast <= 0 ? "Night standby" : "Nominal"), v => Status = v);
        if (Severity != alarm?.Severity)
        {
            Severity = alarm?.Severity;
            PropertyChanged?.Invoke(this, new(nameof(Severity)));
        }
        Updates++;
    }

    void Set<T>(string name, T current, T next, Action<T> assign)
    {
        if (EqualityComparer<T>.Default.Equals(current, next)) return;
        assign(next);
        PropertyChanged?.Invoke(this, new(name));
    }
}
