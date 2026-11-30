namespace Maui.Carbon.Daylight.Tests;

public class PortfolioTests
{
    [Fact]
    public void DelayedCallbacksCatchUpWithoutDoubleCounting()
    {
        var fleet = new Portfolio();
        fleet.Synchronize(TimeSpan.FromSeconds(1.9));
        Assert.Equal(721, fleet.Minute);
        fleet.Synchronize(TimeSpan.FromSeconds(9.5));
        Assert.Equal(729, fleet.Minute);
        fleet.Synchronize(TimeSpan.FromSeconds(9.7));
        Assert.Equal(729, fleet.Minute);
    }

    [Fact]
    public void FleetIsDeterministicAndEquipmentRollsUp()
    {
        var fleet = new Portfolio();
        Assert.Equal(48, fleet.Sites.Length);
        foreach (var site in fleet.Sites)
        {
            var point = fleet.Read(site, fleet.Minute);
            Assert.InRange(point.Actual, 0, site.Capacity);
            Assert.Equal(point.Actual, Enumerable.Range(0, 8).Sum(a =>
                Enumerable.Range(0, 8).Sum(i => fleet.Read(site, fleet.Minute, a, i).Actual)), 7);
        }
    }

    [Fact]
    public void HandoverSurvivesRecoveryAndRestartResetsState()
    {
        var fleet = new Portfolio();
        var site = fleet.Sites[0];
        fleet.Acknowledge(site);
        var snapshot = fleet.Snapshot([site], fleet.Minute, 1, "Reviewed");
        fleet.Synchronize(TimeSpan.FromSeconds(60));
        Assert.False(fleet.Fault(site, fleet.Minute));
        Assert.Contains("acknowledged", snapshot.Body);
        Assert.Contains("derated", snapshot.Body);
        Assert.False(new Portfolio().Reviewed(site));
    }

    [Fact]
    public void HistoryReplaysAcrossMidnightAndTheRegionalCloudMoves()
    {
        var fleet = new Portfolio();
        var site = fleet.Sites[0];
        var first = fleet.Read(site, fleet.Minute - 1440);
        fleet.Synchronize(TimeSpan.FromSeconds(1440));
        Assert.Equal(first, fleet.Read(site, -720));
        Assert.Equal(0, fleet.Read(site, 0).Actual);
        Assert.NotEqual(fleet.Read(site, 720).Actual / site.Capacity,
            fleet.Read(fleet.Sites[12], 720).Actual / fleet.Sites[12].Capacity);
        Assert.Single(fleet.RecentEvents(site, 720), e => e.Contains("derated"));
        Assert.Contains(fleet.RecentEvents(site, 780), e => e.Contains("recovered"));
    }
}

public class SiteRowTests
{
    [Fact]
    public void LiveDirectoryRowsKeepIdentityAndAnnounceRecovery()
    {
        var fleet = new Portfolio();
        var station = fleet.Sites[0];
        var row = new SiteRow(station);
        int notifications = 0;
        row.PropertyChanged += (_, _) => notifications++;
        row.Update(fleet);
        Assert.Equal("Derated", row.Condition);

        fleet.Synchronize(TimeSpan.FromSeconds(60));
        row.Update(fleet);
        Assert.Same(station, row.Station);
        Assert.Equal("Nominal", row.Condition);
        Assert.Equal(Math.Round(fleet.Read(station, fleet.Minute).Actual), row.Power);
        Assert.Equal(2, notifications);
    }

    [Fact]
    public void OnlyFirstInverterDeratesAndAcknowledgementIsEventSpecific()
    {
        var fleet = new Portfolio();
        var station = fleet.Sites[0];
        var failing = fleet.Read(station, fleet.Minute, 0, 0);
        var healthy = fleet.Read(station, fleet.Minute, 0, 1);
        Assert.Equal(healthy.Actual * .15, failing.Actual, 8);
        fleet.Acknowledge(station);
        Assert.True(fleet.Reviewed(station));
        Assert.False(fleet.Reviewed(fleet.Sites[12]));
        fleet.Synchronize(TimeSpan.FromSeconds(1440));
        Assert.False(fleet.Reviewed(station));
    }
}
