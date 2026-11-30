using System.Diagnostics.Metrics;

namespace Maui.Carbon.Daylight.Tests;

public class AlarmTests
{
    [Fact]
    public void AlarmsReplayDeterministicallyAndHoldForTheirWindow()
    {
        var fleet = new Portfolio();
        var first = fleet.ActiveAlarms(fleet.Minute);
        Assert.Equal(first, new Portfolio().ActiveAlarms(fleet.Minute));
        int windowStart = fleet.Minute / Portfolio.AlarmWindow * Portfolio.AlarmWindow;
        var laterInWindow = fleet.ActiveAlarms(windowStart + Portfolio.AlarmWindow - 1);
        Assert.Equal(first.Where(a => a.Message != "Output derated").Select(a => a.Key),
            laterInWindow.Where(a => a.Message != "Output derated").Select(a => a.Key));
        Assert.All(first, a => Assert.True(a.Since <= fleet.Minute));
    }

    [Fact]
    public void StormIntensityScalesTheAlarmCount()
    {
        var fleet = new Portfolio { StormIntensity = 0 };
        // Silent: only the scheduled derating of inverter A1.1 at every twelfth site remains.
        Assert.All(fleet.ActiveAlarms(fleet.Minute), a => Assert.Equal("Output derated", a.Message));
        fleet.StormIntensity = 1;
        int normal = Enumerable.Range(0, 24).Sum(w => fleet.ActiveAlarms(w * Portfolio.AlarmWindow).Count);
        fleet.StormIntensity = 10;
        int storm = Enumerable.Range(0, 24).Sum(w => fleet.ActiveAlarms(w * Portfolio.AlarmWindow).Count);
        Assert.InRange(storm, normal * 6, normal * 14);
    }

    [Fact]
    public void AlarmsSortMostSevereFirstAndAcknowledgeOneAtATime()
    {
        var fleet = new Portfolio { StormIntensity = 10 };
        var alarms = fleet.ActiveAlarms(fleet.Minute);
        Assert.Equal(alarms.OrderBy(a => a.Severity).Select(a => a.Severity), alarms.Select(a => a.Severity));
        fleet.Acknowledge(alarms[0]);
        Assert.True(fleet.IsAcknowledged(alarms[0]));
        Assert.False(fleet.IsAcknowledged(alarms[1]));
    }

    [Fact]
    public void CoolingFaultsRunHotterAndDeratingCutsEfficiency()
    {
        var fleet = new Portfolio { StormIntensity = 10 };
        var hot = fleet.ActiveAlarms(fleet.Minute).First(a => a.Message is "Cabinet temperature high" or "Cooling fan speed low");
        fleet.StormIntensity = 0;
        double calm = fleet.Temperature(hot.Site, hot.Array, hot.Inverter, fleet.Minute);
        fleet.StormIntensity = 10;
        Assert.Equal(calm + 14, fleet.Temperature(hot.Site, hot.Array, hot.Inverter, fleet.Minute), 6);
        var site = fleet.Sites[0];
        Assert.True(fleet.Efficiency(site, 0, 0, fleet.Minute) < fleet.Efficiency(site, 0, 0, fleet.Minute + 120) - 5);
    }
}

public class InverterRowTests
{
    [Fact]
    public void RowsAnnounceOnlyTheValuesThatMoved()
    {
        var fleet = new Portfolio();
        var row = new InverterRow(fleet.Sites[0], 0, 0);
        var changed = new List<string?>();
        row.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        row.Update(fleet);
        Assert.Contains(nameof(InverterRow.Output), changed);
        Assert.Equal("Output derated", row.Status);
        Assert.Equal(AlarmSeverity.Major, row.Severity);
        changed.Clear();
        row.Update(fleet);
        Assert.Empty(changed);
        Assert.Equal(2, row.Updates);
        Assert.InRange(row.Load, 0, 1);
    }

    [Fact]
    public void NightStandbyHasNoOutput()
    {
        var fleet = new Portfolio { StormIntensity = 0 };
        fleet.Synchronize(TimeSpan.FromSeconds(720));
        var row = new InverterRow(fleet.Sites[5], 3, 4);
        row.Update(fleet);
        Assert.Equal(0, row.Output);
        Assert.Equal("Night standby", row.Status);
    }
}

public class MeterTallyTests
{
    [Fact]
    public void TalliesDurationsPerInstrumentAndComponentAndRollsTheWindow()
    {
        using var meter = new Meter("Daylight.Tests." + Guid.NewGuid());
        using var tally = new MeterTally(meter.Name);
        var draw = meter.CreateHistogram<double>("carbon.draw.duration");
        for (int i = 1; i <= 20; i++) draw.Record(i / 1000d, new KeyValuePair<string, object?>(MeterTally.ComponentTag, "CdsButton"));
        draw.Record(.5, new KeyValuePair<string, object?>(MeterTally.ComponentTag, "CdsLineChart"));

        var window = tally.Window(reset: true);
        var button = window.Single(s => s.Component == "CdsButton");
        Assert.Equal(20, button.Count);
        Assert.Equal(210, button.TotalMs, 6);
        Assert.Equal(20, button.MaxMs, 6);
        Assert.Equal(19, button.P95Ms, 6);
        Assert.Equal(20, button.WindowCount);
        Assert.Equal((21L, 710d), (tally.Total("carbon.draw.duration").Count, Math.Round(tally.Total("carbon.draw.duration").Ms, 6)));

        var next = tally.Window(reset: false).Single(s => s.Component == "CdsButton");
        Assert.Equal(0, next.WindowCount);
        Assert.Equal(20, next.Count);
    }
}
