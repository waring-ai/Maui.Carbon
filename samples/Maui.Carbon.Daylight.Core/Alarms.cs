namespace Maui.Carbon.Daylight;

public enum AlarmSeverity { Critical, Major, Minor }

/// <summary>An equipment alarm on one inverter, raised at <see cref="Since"/> (a simulation minute).</summary>
public sealed record Alarm(Station Site, int Array, int Inverter, AlarmSeverity Severity, string Message, int Since)
{
    public string Equipment => $"A{Array + 1}.{Inverter + 1}";
    public string Key => $"{Site.Id}:{Array}:{Inverter}:{Since}:{Message}";
}

public sealed partial class Portfolio
{
    public const int ArraysPerSite = 8;
    public const int InvertersPerArray = 8;
    /// <summary>Alarms are re-rolled for every inverter each window of this many simulation minutes.</summary>
    public const int AlarmWindow = 15;
    static readonly string[] AlarmMessages =
    [
        "Cabinet temperature high", "Cooling fan speed low", "Insulation resistance low", "String current imbalance",
        "Grid frequency excursion", "Communications latency", "DC arc fault suspected", "Tracker motor stalled",
    ];

    /// <summary>Scales how many alarms the fleet raises: 0 is silent, 1 is a normal day, 10 is an alarm storm.</summary>
    public double StormIntensity { get; set; } = 1;

    readonly HashSet<string> _acknowledgedAlarms = [];
    public bool IsAcknowledged(Alarm alarm) => _acknowledgedAlarms.Contains(alarm.Key);
    public void Acknowledge(Alarm alarm) => _acknowledgedAlarms.Add(alarm.Key);

    static double Unit(int a, int b, int c)
    {
        unchecked
        {
            uint h = (uint)a * 2654435761u ^ (uint)b * 2246822519u ^ (uint)c * 3266489917u;
            h ^= h >> 15; h *= 2246822519u; h ^= h >> 13; h *= 3266489917u; h ^= h >> 16;
            return h / (double)uint.MaxValue;
        }
    }

    static int Window(int minute) => (int)Math.Floor(minute / (double)AlarmWindow);

    /// <summary>The alarm an inverter shows at a minute, if any: deterministic, so any past minute can be replayed.</summary>
    public Alarm? AlarmAt(Station site, int array, int inverter, int minute)
    {
        if (array == 0 && inverter == 0 && Fault(site, minute))
            return new(site, 0, 0, AlarmSeverity.Major, "Output derated", Day(minute) * 1440 + 690);
        int unit = site.Id * 64 + array * 8 + inverter, window = Window(minute);
        if (Unit(unit, window, 1) >= .004 * StormIntensity) return null;
        double roll = Unit(unit, window, 2);
        var severity = roll < .12 ? AlarmSeverity.Critical : roll < .45 ? AlarmSeverity.Major : AlarmSeverity.Minor;
        return new(site, array, inverter, severity, AlarmMessages[(int)(Unit(unit, window, 3) * AlarmMessages.Length) % AlarmMessages.Length], window * AlarmWindow);
    }

    /// <summary>Every active alarm across the fleet's 3,072 inverters, most severe first.</summary>
    public List<Alarm> ActiveAlarms(int minute)
    {
        var alarms = new List<Alarm>();
        foreach (var site in Sites)
            for (int a = 0; a < ArraysPerSite; a++)
                for (int i = 0; i < InvertersPerArray; i++)
                    if (AlarmAt(site, a, i, minute) is { } alarm) alarms.Add(alarm);
        alarms.Sort((x, y) => x.Severity != y.Severity ? x.Severity.CompareTo(y.Severity) : x.Site.Id != y.Site.Id ? x.Site.Id.CompareTo(y.Site.Id) : (x.Array * 8 + x.Inverter).CompareTo(y.Array * 8 + y.Inverter));
        return alarms;
    }

    /// <summary>Inverter cabinet temperature (°C): ambient plus load heating, plus a cooling fault when one is raised.</summary>
    public double Temperature(Station site, int array, int inverter, int minute)
    {
        var reading = Read(site, minute, array, inverter);
        double load = reading.Forecast <= 0 ? 0 : reading.Actual / (site.Capacity / 64d);
        double ambient = 17 + 9 * Math.Max(0, Math.Sin(Math.PI * (minute - Day(minute) * 1440 - 420) / 840));
        var alarm = AlarmAt(site, array, inverter, minute);
        bool cooling = alarm?.Message is "Cabinet temperature high" or "Cooling fan speed low";
        return ambient + 21 * load + (cooling ? 14 : 0) + 2 * Unit(site.Id * 64 + array * 8 + inverter, 0, 4);
    }

    /// <summary>Conversion efficiency (%): a per-unit baseline, lower while the unit is derated.</summary>
    public double Efficiency(Station site, int array, int inverter, int minute) =>
        96.4 + 1.3 * Unit(site.Id * 64 + array * 8 + inverter, 0, 5) - (array == 0 && inverter == 0 && Fault(site, minute) ? 7.5 : 0);
}
