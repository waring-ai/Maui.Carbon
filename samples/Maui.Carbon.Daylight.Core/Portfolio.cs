namespace Maui.Carbon.Daylight;

public sealed record Station(int Id, string Name, string Region, int Capacity);
public readonly record struct Reading(double Forecast, double Actual);
public sealed record Handover(DateTime At, string Title, string Body);

public sealed partial class Portfolio
{
    public static readonly string[] Regions = ["Atlantic", "Mediterranean", "Pacific", "Southern"];
    static readonly string[] Locations = ["Harbour", "Saltmarsh", "Juniper", "Mesa", "Highland", "Copper",
        "Sundial", "Cedar", "Silverlake", "Orchard", "Beacon", "Canyon"];
    public Station[] Sites { get; } = Enumerable.Range(0, 48).Select(i =>
        new Station(i, Locations[i % 12] + " " + Regions[i / 12], Regions[i / 12], 3200 + i * 64)).ToArray();
    const int OpeningMinute = 720;
    public int Minute { get; private set; } = OpeningMinute;
    public DateTime Time(int minute) => new DateTime(2026, 6, 15).AddMinutes(minute);
    // Only foreground time counts. A late dispatcher callback skips to the current sample
    // in one render; the analytical model can still reconstruct every intermediate reading.
    public void Synchronize(TimeSpan activeTime) =>
        Minute = Math.Max(Minute, OpeningMinute + (int)activeTime.TotalSeconds);
    public List<Handover> Reports { get; } = [];
    public Dictionary<int, string> Notes { get; } = [];
    readonly HashSet<(int Site, int Day)> _reviewed = [];
    static int Day(int minute) => (int)Math.Floor(minute / 1440d);
    public bool Fault(Station site, int minute) => site.Id % 12 == 0 && minute - Day(minute) * 1440 is >= 690 and < 780;
    public IEnumerable<string> RecentEvents(Station site, int minute)
    {
        if (site.Id % 12 != 0) yield break;
        int today = Day(minute);
        for (int day = today; day >= today - 1; day--)
        {
            int start = day * 1440 + 690;
            int end = start + 90;
            if (end <= minute && end > minute - 1440)
                yield return $"{Time(end):ddd HH:mm}  ·  {site.Name}  ·  A1.1 recovered";
            if (start <= minute && start > minute - 1440)
                yield return $"{Time(start):ddd HH:mm}  ·  {site.Name}  ·  A1.1 derated" +
                    (_reviewed.Contains((site.Id, day)) ? " · Acknowledged" : "");
        }
    }

    public bool Reviewed(Station site) => _reviewed.Contains((site.Id, Day(Minute)));
    public void Acknowledge(Station site)
    {
        if (Fault(site, Minute)) _reviewed.Add((site.Id, Day(Minute)));
    }

    // Reconstruct any historical sample from identifiers and time, without retaining an ever-growing stream.
    public Reading Read(Station site, int minute, int? array = null, int? inverter = null)
    {
        int local = minute - Day(minute) * 1440;
        double sunlight = Math.Max(0, Math.Sin(Math.PI * (local - 360) / 720));
        double cloud = .96 - .35 * Math.Pow(Math.Max(0, Math.Cos((minute - site.Id * 4) / 65d)), 8);
        int units = inverter.HasValue ? 1 : array.HasValue ? 8 : 64;
        bool affected = Fault(site, minute) && (array is null or 0) && (inverter is null or 0);
        double perUnit = site.Capacity * sunlight / 64;
        return new(perUnit * units, perUnit * cloud * (units - (affected ? .85 : 0)));
    }

    public Handover Snapshot(IEnumerable<Station> sites, int minute, int hours, string note)
    {
        string Summary(Station site)
        {
            var read = Read(site, minute);
            double energy = Enumerable.Range(1, hours * 12).Sum(i => Read(site, minute - hours * 60 + 5 * i).Actual / 12);
            return $"{site.Name}  ·  {read.Actual:N0} / {read.Forecast:N0} kW  ·  {energy:N0} kWh over {hours} h\n" +
                (Fault(site, minute) ? "Inverter A1.1 derated" : "Equipment nominal") +
                (_reviewed.Contains((site.Id, Day(minute))) ? " · Event acknowledged" : "") + "\n" + Notes.GetValueOrDefault(site.Id);
        }
        return new(Time(minute), $"Shift handover · {Time(minute):HH:mm}", string.Join("\n\n", sites.Select(Summary)) + "\n\n" + note);
    }
}
