using System.Diagnostics;

namespace Maui.Carbon.Daylight;

public partial class OperationsPage
{
    List<WeakReference<View>>? retiredScreens;
    long updateTicks, visitTicks;
    int tickCount, visitTickCount;

    void Tick(object? sender, EventArgs e)
    {
        long start = Stopwatch.GetTimestamp();
        fleet.Synchronize(activeTime.Elapsed);
        BackgroundTick();
        refresh();
        long spent = Stopwatch.GetTimestamp() - start;
        updateTicks += spent;
        visitTicks += spent;
        tickCount++;
        visitTickCount++;
    }

    internal void AttachExercise(Window window)
    {
        string? output = Environment.GetEnvironmentVariable("DAYLIGHT_EXERCISE_DIR");
        if (string.IsNullOrEmpty(output)) return;
        int seconds = int.TryParse(Environment.GetEnvironmentVariable("DAYLIGHT_EXERCISE_SECONDS"), out int value)
            ? Math.Clamp(value, 12, 3600) : 1800;
        window.Created += (_, _) => Dispatcher.DispatchDelayed(TimeSpan.FromSeconds(2), async () =>
        {
            try
            {
                Directory.CreateDirectory(output);
                await Exercise(window, output, seconds);
                Environment.Exit(0);
            }
            catch (Exception error)
            {
                File.WriteAllText(Path.Combine(output, "failure.txt"), error.ToString());
                Environment.Exit(1);
            }
        });
    }

    async Task Exercise(Window window, string output, int seconds)
    {
        using var samples = File.CreateText(Path.Combine(output, "telemetry.csv"));
        await samples.WriteLineAsync("wall_seconds,route,sim_minute,mean_update_ms,managed_bytes,working_set_bytes,cached_views,retired_views_alive,missed_ticks,visit_tick_ms,active_alarms,carbon_draws,carbon_draw_ms,carbon_measures,carbon_rebuilds,theme_switch_max_ms");
        retiredScreens = [];
        int startMinute = fleet.Minute;
        int startingTicks = tickCount;
        var elapsed = Stopwatch.StartNew();
        int visit = 0;
        while (elapsed.Elapsed.TotalSeconds < seconds || visit < Routes * 2)
        {
            int next = visit % Routes;
            bool narrow = visit / Routes % 2 != 0;
            bool firstRounds = visit < Routes * 2;
            visitTicks = 0;
            visitTickCount = 0;
            if (next == 0)
            {
                window.Width = narrow ? 768 : 1440;
                window.Height = narrow ? 1024 : 900;
            }
            if (next == 2) Open(fleet.Sites[visit / Routes % 48]);
            else Go(next);
            await Task.Delay(800);
            if (firstRounds) await Capture(output, $"{(narrow ? "narrow" : "desktop")}-{next}");
            if (next == 1)
            {
                var search = Find<CdsSearch>(pages[1]).Single();
                search.Text = "No matching station";
                if (firstRounds) await Capture(output, $"empty-directory-{visit}");
                search.Text = "";
                Find<CdsSelect>(pages[1]).First().SelectedIndex = visit / Routes % 5;
            }
            if (next == 2)
            {
                var tree = Find<CdsTreeView>(pages[2]).Single();
                tree.SelectedNode = tree.Nodes[0].Children[0].Children[0];
                Find<CdsButton>(pages[2]).First(b => b.Text == "Inspect equipment").Command?.Execute(null);
                await Task.Delay(400);
                if (firstRounds) await Capture(output, $"equipment-inspector-{visit}");
                if (fleet.Fault(site, fleet.Minute)) fleet.Acknowledge(site);
                if (visit == 2)
                {
                    var host = CdsOverlayHost.Find(this);
                    if (host is null || !host.RouteKey(new CdsKeyEventArgs(CdsKey.Escape)))
                        throw new InvalidOperationException("Escape did not dismiss the equipment inspector.");
                }
                Inspector.IsOpen = false;
            }
            if (next == 3 && firstRounds)
            {
                var line = Find<CdsLineChart>(pages[3]).Single();
                var freeze = Find<CdsButton>(pages[3]).First(b => b.Text == "Freeze time window");
                freeze.Command?.Execute(null);
                var before = line.Data;
                await Task.Delay(1250);
                if (!ReferenceEquals(before, line.Data)) throw new InvalidOperationException("Frozen analysis advanced.");
                freeze.Command?.Execute(null);
                line.SelectedGroups = [Selected()[0].Name];
                await Task.Delay(1150);
                if (line.SelectedGroups?.Count != 1) throw new InvalidOperationException("Legend selection was lost on refresh.");
                line.SelectedGroups = null;
            }
            if (next == 4 && firstRounds)
            {
                var toggle = Find<CdsButton>(pages[4]).First(b => b.Text == "Pause display");
                var trend = Find<CdsSparklineChart>(pages[4]).First();
                toggle.Command?.Execute(null);
                var series = trend.Data;
                await Task.Delay(1300);
                if (!ReferenceEquals(series, trend.Data)) throw new InvalidOperationException("Paused wallboard advanced.");
                toggle.Command?.Execute(null);
                if (ReferenceEquals(series, trend.Data)) throw new InvalidOperationException("Wallboard did not catch up.");
            }
            if (next == 5 && firstRounds)
            {
                int beforeCount = fleet.Reports.Count;
                BeginReport();
                await Task.Delay(400);
                await PressPrimary();
                ReportNote.Text = "Inspect array 1 at the next shift.";
                await PressPrimary();
                await Capture(output, $"report-preview-{visit}");
                await PressPrimary();
                if (fleet.Reports.Count != beforeCount + 1) throw new InvalidOperationException("Handover was not published.");
            }
            if (next >= 6) await StressLab(next, output, firstRounds, visit);
            retiredScreens.RemoveAll(reference => !reference.TryGetTarget(out _));
            using var process = Process.GetCurrentProcess();
            var draws = carbonMeter.Total(CdsMetrics.DrawDuration);
            double mean = tickCount == 0 ? 0 : updateTicks * 1000d / Stopwatch.Frequency / tickCount;
            await samples.WriteLineAsync(FormattableString.Invariant(
                $"{elapsed.Elapsed.TotalSeconds:F1},{next},{fleet.Minute},{mean:F2},{GC.GetTotalMemory(false)},{process.WorkingSet64},{pages.Count},{retiredScreens.Count},{Math.Max(0, (int)elapsed.Elapsed.TotalSeconds - (tickCount - startingTicks))},{(visitTickCount == 0 ? 0 : visitTicks * 1000d / Stopwatch.Frequency / visitTickCount):F2},{activeAlarms.Count},{draws.Count},{draws.Ms:F1},{carbonMeter.Total(CdsMetrics.MeasureDuration).Count},{carbonMeter.Total(CdsMetrics.RebuildDuration).Count},{(themeSwitches.Count == 0 ? 0 : themeSwitches.Max(t => t.Ms)):F0}"));
            await samples.FlushAsync();
            visit++;
            await Task.Delay(seconds <= 60 ? 100 : 4000);
        }
        if (pages.Count != Routes || fleet.Minute <= startMinute) throw new InvalidOperationException("Navigation or simulation stalled.");
    }


    const int Routes = 12;

    // Drives the stress lab screens: each step pushes one part of the framework and checks the screen kept up.
    // Each measured step writes a row to stress.csv: how long the action took on the UI thread, then the Maui.Carbon
    // meter's work (draws, measures, arranges, rebuilds) from the action through a settle period, and its costliest components.
    StreamWriter? stress;

    async Task Step(string name, Action act, int settleMs = 1200)
    {
        var before = carbonMeter.Window(false).ToDictionary(s => (s.Instrument, s.Component));
        long start = Stopwatch.GetTimestamp();
        act();
        double ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        await Task.Delay(settleMs);
        var delta = carbonMeter.Window(false).Select(s =>
        {
            var b = before.GetValueOrDefault((s.Instrument, s.Component));
            return (Instrument: Short(s.Instrument), s.Component, Count: s.Count - (b?.Count ?? 0), Ms: s.TotalMs - (b?.TotalMs ?? 0));
        }).Where(d => d.Count > 0).ToArray();
        string Of(string instrument) => FormattableString.Invariant($"{delta.Where(d => d.Instrument == instrument).Sum(d => d.Count)},{delta.Where(d => d.Instrument == instrument).Sum(d => d.Ms):F1}");
        string top = string.Join(" ", delta.GroupBy(d => d.Component).OrderByDescending(g => g.Sum(d => d.Ms)).Take(4)
            .Select(g => FormattableString.Invariant($"{g.Key}={g.Sum(d => d.Ms):F0}ms")));
        if (stress is not null)
        {
            await stress.WriteLineAsync(FormattableString.Invariant($"{name},{ms:F1},{Of("draw")},{Of("measure")},{Of("arrange")},{Of("rebuild")},{top}"));
            await stress.FlushAsync();
        }
    }

    async Task StressLab(int route, string output, bool firstRounds, int visit)
    {
        if (stress is null)
        {
            stress = File.CreateText(Path.Combine(output, "stress.csv"));
            await stress.WriteLineAsync("step,action_ms,draws,draw_ms,measures,measure_ms,arranges,arrange_ms,rebuilds,rebuild_ms,costliest_components");
        }
        var page = pages[route];
        switch (route)
        {
            case 6:
            {
                var table = Find<CdsDataTable>(page).Single();
                await Step("matrix-search", () => table.SearchText = "Harbour", 600);
                if (table.TotalRowCount != 3072 || table.VisibleRowCount != 256)
                    throw new InvalidOperationException($"Inverter search showed {table.VisibleRowCount} of {table.TotalRowCount} rows, expected 256 of 3072.");
                await Step("matrix-sort", () => { table.SortKey = "Temperature"; table.SortDirection = CdsSortDirection.Descending; }, 600);
                await Step("matrix-expand-select", () =>
                {
                    table.ExpandedRows = inverters.Where(r => r.Site.Name.StartsWith("Harbour")).Take(3).ToList<object>();
                    table.SelectedRows = inverters.Where(r => r.Site.Name.StartsWith("Harbour")).Take(40).ToList<object>();
                });
                if (firstRounds) await Capture(output, $"inverter-matrix-{visit}");
                await Step("matrix-live-tick", () => { }, 1100);
                table.ExpandedRows = new List<object>();
                table.BatchActions.Single(a => a.Label == "Plan dispatch").Command!.Execute(null);
                await Task.Delay(500);
                if (this.route != 9) throw new InvalidOperationException("Plan dispatch did not open the dispatch planner.");
                if (dispatchSelection.Count != 0) throw new InvalidOperationException("The dispatch planner did not take the matrix selection.");
                table.SearchText = "";
                table.SortDirection = CdsSortDirection.None;
                Go(6);
                break;
            }
            case 7:
            {
                await Step("wall-live-tick", () => { }, 1100);
                if (firstRounds) await Capture(output, $"telemetry-wall-{visit}");
                var cadence = Find<CdsContentSwitcher>(page).First();
                var heat = Find<CdsHeatmapChart>(page).Single();
                cadence.SelectedIndex = 2;
                var before = heat.Data;
                await Task.Delay(1300);
                if (!ReferenceEquals(before, heat.Data)) throw new InvalidOperationException("Paused telemetry wall advanced.");
                cadence.SelectedIndex = 0;
                if (firstRounds)
                {
                    var skeletons = Find<CdsToggle>(page).First();
                    await Step("wall-skeletons-on", () => skeletons.IsToggled = true, 600);
                    await Capture(output, $"telemetry-wall-loading-{visit}");
                    await Step("wall-skeletons-off", () => skeletons.IsToggled = false, 600);
                }
                break;
            }
            case 8:
            {
                var density = Find<CdsContentSwitcher>(page).First();
                var zones = Find<CdsToggle>(page).First();
                for (int d = 0; d < 3; d++)
                {
                    if (density.SelectedIndex == d) density.SelectedIndex = (d + 1) % 3;
                    await Step($"mosaic-build-{(d == 0 ? "48-sites" : d == 1 ? "384-arrays" : "384-arrays-with-trends")}", () => density.SelectedIndex = d, 1500);
                    await Step($"mosaic-tick-{d}", () => { }, 1100);
                }
                int tiles = Find<CdsClickableTile>(page).Count();
                if (tiles != 384) throw new InvalidOperationException($"Array mosaic built {tiles} tiles, expected 384.");
                if (firstRounds) await Capture(output, $"array-mosaic-{visit}");
                await Step($"mosaic-zones-{(zones.IsToggled ? "off" : "on")}", () => zones.IsToggled = !zones.IsToggled, 1500);
                if (Find<CdsTheme>(page).Count() != (zones.IsToggled ? 4 : 0)) throw new InvalidOperationException("Theme zones did not follow the toggle.");
                if (firstRounds) await Capture(output, $"array-mosaic-zones-{visit}");
                for (int i = 0; i < ThemeCycle.Length; i++)
                {
                    await Step($"theme-to-{ThemeCycle[(themeIndex + 1) % ThemeCycle.Length]}", CycleTheme, 800);
                    if (firstRounds && i < ThemeCycle.Length - 1) await Capture(output, $"array-mosaic-theme-{ThemeCycle[themeIndex]}-{visit}");
                }
                if (CdsThemeManager.Current != CdsThemeName.G10) throw new InvalidOperationException("Theme cycle did not return to G10.");
                // Leave the lighter density built, so later rounds keep moving.
                density.SelectedIndex = 1;
                break;
            }
            case 9:
            {
                var planner = crewPlanner ?? throw new InvalidOperationException("Dispatch planner is not built.");
                if (planner.RosterCount() > 300) await Step("dispatch-clear-roster", () => Find<CdsButton>(page).First(b => b.Text == "Clear roster").Command!.Execute(null), 600);
                await Step("dispatch-add-100-crew", () => planner.AddCrew(100));
                if (planner.RosterCount() < 100) throw new InvalidOperationException("Crew rows were not added.");
                if (firstRounds && planner.Validate()) throw new InvalidOperationException("An incomplete dispatch passed validation.");
                if (firstRounds) await Capture(output, $"dispatch-invalid-{visit}");
                planner.FillValid();
                int before = dispatchedOrders;
                await Step("dispatch-review", planner.Review, 600);
                if (!DispatchConfirm.IsOpen) throw new InvalidOperationException("A complete dispatch did not open the confirmation.");
                if (firstRounds) await Capture(output, $"dispatch-confirm-{visit}");
                await PressModalPrimary();
                if (dispatchedOrders != before + 1 || DispatchConfirm.IsOpen) throw new InvalidOperationException("Confirming did not dispatch the crew.");
                break;
            }
            case 10:
            {
                var intensity = Find<CdsSlider>(page).Single();
                double level = firstRounds || visit / Routes % 2 == 0 ? 10 : 2;
                intensity.Value = level;
                await Step($"alarm-storm-{level}", () => { }, 2200);
                if (level == 10 && activeAlarms.Count < 40) throw new InvalidOperationException($"Storm intensity 10 raised only {activeAlarms.Count} alarms.");
                if (firstRounds)
                {
                    await Step("alarm-25-toasts", () => Find<CdsButton>(page).First(b => b.Text == "Show 25 toasts").Command!.Execute(null), 700);
                    await Capture(output, $"alarm-storm-{visit}");
                    await Step("alarm-panel-open", () => AlarmAction.Command!.Execute(null), 600);
                    if (!AlarmPanel.IsOpen || alarmFeed.Count == 0) throw new InvalidOperationException("The alarm panel did not open with alarms.");
                    await Capture(output, $"alarm-panel-{visit}");
                    AlarmPanel.IsOpen = false;
                }
                break;
            }
            case 11:
            {
                await Step("telemetry-live-tick", () => { }, 1200);
                if (carbonMeter.Total(CdsMetrics.DrawDuration).Count == 0) throw new InvalidOperationException("The Maui.Carbon meter recorded no draws (is MetricsSupport on?).");
                if (firstRounds) await Capture(output, $"framework-telemetry-{visit}");
                break;
            }
        }
    }

    // Presses the open modal's primary button (the last of its footer buttons) the way a pointer would.
    async Task PressModalPrimary()
    {
        var roots = new List<IVisualTreeElement> { DispatchConfirm };
        if (CdsOverlayHost.Find(this) is IVisualTreeElement host) roots.Add(host);
        roots.Add(this);
        var footer = roots.SelectMany(r => r.GetVisualTreeDescendants().OfType<CdsModalFooter>()).FirstOrDefault(f => f.IsVisible)
            ?? throw new InvalidOperationException("No modal footer is showing.");
        var hit = (IButton)Find<CdsHitTarget>(footer).Last();
        hit.Pressed();
        hit.Released();
        hit.Clicked();
        await Task.Delay(450);
    }

    static IEnumerable<T> Find<T>(View root) => ((IVisualTreeElement)root).GetVisualTreeDescendants().OfType<T>();

    async Task PressPrimary()
    {
        var primary = Composer.Actions.First(b => b.Kind == CdsButtonKind.Primary);
        var hit = (IButton)Find<CdsHitTarget>(primary).First();
        hit.Pressed();
        hit.Released();
        hit.Clicked();
        await Task.Delay(450);
    }

    async Task Capture(string output, string name)
    {
        var image = await this.CaptureAsync() ?? throw new InvalidOperationException("No rendered page.");
        await using var input = await image.OpenReadAsync(ScreenshotFormat.Png);
        await using var file = File.Create(Path.Combine(output, name + ".png"));
        await input.CopyToAsync(file);
    }
}
