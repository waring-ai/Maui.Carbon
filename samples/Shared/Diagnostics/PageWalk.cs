using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

namespace Maui.Carbon.Samples.Diagnostics;

/// <summary>
/// An app the walk can visit: its name for the report, the stops in order, and a sentence on what a second pass shows.
/// </summary>
internal sealed record WalkApp(string Name, Func<IReadOnlyList<WalkStop>> Stops, string RevisitNote);

/// <summary>
/// One stop of a walk: a page, screen or open state. <see cref="Navigate"/> is measured; <see cref="Root"/> returns the
/// element to count once the stop is on screen (null until it is; the walk also waits for it to be loaded).
/// </summary>
/// <param name="Category">A group for <c>--category</c> and the report.</param>
/// <param name="Title">The name in the report; without spaces, a <c>--pages</c> filter.</param>
/// <param name="Route">The stop's route, also a <c>--pages</c> filter.</param>
internal sealed record WalkStop(string Category, string Title, string Route, Func<Task> Navigate, Func<Element?> Root)
{
    /// <summary>Runs before the stop, unmeasured (the walk waits for the main thread to go quiet after it).</summary>
    public Func<Task>? Before { get; init; }

    /// <summary>Runs after the stop is counted, unmeasured: closes what the stop opened.</summary>
    public Func<Task>? After { get; init; }

    /// <summary>A note for the report, read before navigating ("already open").</summary>
    public Func<string?>? Note { get; init; }
}

/// <summary>
/// Walk mode for performance work, shared by the gallery and Relay: launch with <c>--walk &lt;dir&gt;</c> or CARBON_WALK_DIR
/// (tools/profile-gallery.sh and tools/profile-relay.sh do this, under dotTrace or dotMemory). The app visits every stop of
/// its <see cref="WalkApp"/> in order, measures each one, writes <c>walk.csv</c> and <c>walk-report.md</c> to the directory
/// and quits.
/// </summary>
/// <remarks>
/// <para>Per stop, from the start of navigation until the next one starts: the navigation and load times, the time until
/// the main thread goes quiet (no stall of 50 ms or more for 250 ms), the longest main-thread stall, the total time lost
/// to stalls, managed allocations, GC counts, first-chance exceptions, and the managed heap and working set afterwards.</para>
/// <para>Options (environment variables; the first two also as <c>--category</c> and <c>--pages</c>):
/// CARBON_WALK_CATEGORY (a stop's category), CARBON_WALK_PAGES (titles without spaces or routes, comma separated),
/// CARBON_WALK_PASSES (default 1; a second pass revisits what the app keeps), CARBON_WALK_SCROLL=1 (also scroll each stop
/// to the bottom) and CARBON_WALK_SETTLE_MS (extra time on each stop once quiet, default 300).</para>
/// <para>Once a stop has settled the walk counts the visual tree under its root: elements, native views (hidden ones too)
/// and, per Carbon control type, the native views the control builds itself (walk-controls.csv and the report's "Native
/// views by Carbon control"). It also totals the Maui.Carbon meter per stop (draws, visuals, measures, arranges, rebuilds).
/// On Mac Catalyst a page's stall time and allocations grow with its native views (about 0.9 ms and 35 KB each), and
/// dotTrace's Timeline stacks stop at the UIKit-to-managed transitions, so these counts are what attribute a slow stop to
/// the controls on it.</para>
/// <para>Each row records when the stop started, in seconds since the process started, to find it on a dotTrace Timeline.
/// Under dotMemory (CARBON_WALK_DOTMEMORY_REQUESTS and CARBON_WALK_DOTMEMORY_LOG, set by the profile script), the walk
/// turns on allocation collection and takes a memory snapshot before it starts and after each pass. dotTrace needs nothing
/// from the walk: it records the whole run and saves on exit.</para>
/// </remarks>
internal static class PageWalk
{
    public static void AttachIfRequested(Window window, WalkApp app)
    {
        var args = Environment.GetCommandLineArgs();
        string? Arg(string name, string env)
        {
            var i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : Environment.GetEnvironmentVariable(env);
        }

        var dir = Arg("--walk", "CARBON_WALK_DIR");
        if (string.IsNullOrEmpty(dir)) return;
        Directory.CreateDirectory(dir);
        var options = new WalkOptions(
            dir,
            Arg("--category", "CARBON_WALK_CATEGORY"),
            Arg("--pages", "CARBON_WALK_PAGES")?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
            Math.Max(1, EnvInt("CARBON_WALK_PASSES", 1)),
            Environment.GetEnvironmentVariable("CARBON_WALK_SCROLL") == "1",
            Math.Max(0, EnvInt("CARBON_WALK_SETTLE_MS", 300)));

        var started = false;
        async void Start()
        {
            if (started) return;
            started = true;
            try
            {
                await RunAsync(window.Dispatcher, app, options);
            }
            catch (Exception ex)
            {
                File.AppendAllText(Path.Combine(dir, "walk-error.txt"), ex + "\n");
            }
            Application.Current?.Quit();
        }
        // As in SnapshotRunner: launched from a shell the window may never activate, so also start from timers.
        window.Created += (_, _) => window.Dispatcher.DispatchDelayed(TimeSpan.FromSeconds(2), Start);
        window.Activated += (_, _) => Start();
        Application.Current?.Dispatcher.DispatchDelayed(TimeSpan.FromSeconds(4), Start);
    }

    static int EnvInt(string name, int fallback) =>
        int.TryParse(Environment.GetEnvironmentVariable(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : fallback;

    static async Task RunAsync(IDispatcher dispatcher, WalkApp app, WalkOptions o)
    {
        var stops = app.Stops()
            .Where(s => o.Category is null || string.Equals(s.Category, o.Category, StringComparison.OrdinalIgnoreCase))
            .Where(s => o.Pages is null || o.Pages.Any(p =>
                string.Equals(p, s.Title.Replace(" ", "", StringComparison.Ordinal), StringComparison.OrdinalIgnoreCase) ||
                string.Equals(p, s.Route, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        var exceptions = 0;
        AppDomain.CurrentDomain.FirstChanceException += (_, _) => Interlocked.Increment(ref exceptions);
        var dotMemory = DotMemoryControl.FromEnvironment();
        // The profile script says which profiler it started (dotTrace's timeline mode leaves no trace in the process).
        var profiler = Environment.GetEnvironmentVariable("CARBON_WALK_PROFILER") is { Length: > 0 } named ? named : "none";
        // iOS does not report a process start time (Mac Catalyst does); there the walk's clock starts here.
        var processStart = DateTime.Now;
        if (!OperatingSystem.IsIOS() || OperatingSystem.IsMacCatalyst()) processStart = Process.GetCurrentProcess().StartTime;
        var beat = new Heartbeat(dispatcher);
        using var metrics = new VisitMetrics();
        var rows = new List<WalkRow>();
        var retention = new RetentionCheck();

        // Let startup finish so the first page is not charged for it.
        await Task.Delay(1500);
        await WaitForQuietAsync(beat, beat.Now);
        if (dotMemory is not null && await dotMemory.WaitConnectedAsync())
        {
            dotMemory.CollectAllocations();
            await dotMemory.SnapshotAsync("Before walk");
        }

        var walkClock = Stopwatch.StartNew();
        for (var pass = 1; pass <= o.Passes; pass++)
        {
            for (var i = 0; i < stops.Count; i++)
            {
                var stop = stops[i];
                if (stop.Before is not null)
                {
                    await stop.Before();
                    await WaitForQuietAsync(beat, beat.Now);
                }
                rows.Add(await VisitAsync(stop, i + 1, pass, beat, metrics, o, () => exceptions, (DateTime.Now - processStart).TotalSeconds));
                retention.Track(stop.Root(), pass, stop.Title);
                if (stop.After is not null)
                {
                    try
                    {
                        await stop.After();
                    }
                    catch (Exception ex)
                    {
                        File.AppendAllText(Path.Combine(o.Dir, "walk-exceptions.txt"), $"{stop.Route} (pass {pass}, after): {ex}\n\n");
                    }
                    await WaitForQuietAsync(beat, beat.Now);
                }
            }
            if (dotMemory is { Connected: true, Disconnected: false }) await dotMemory.SnapshotAsync($"After pass {pass}");
        }
        walkClock.Stop();
        beat.Stop();
        var retained = await retention.CollectAsync();
        await File.WriteAllTextAsync(Path.Combine(o.Dir, "walk-retained.csv"), retained.Csv);
        if (dotMemory is not null)
            profiler += !dotMemory.Connected ? " (dotMemory never connected: no snapshots)"
                : dotMemory.Disconnected ? $" (dotMemory lost the app during start-up: {dotMemory.Saved} of {dotMemory.Requested} snapshots saved)"
                : $" ({dotMemory.Saved} of {dotMemory.Requested} snapshots saved)";

        await File.WriteAllTextAsync(Path.Combine(o.Dir, "walk.csv"), WalkRow.ToCsv(rows));
        await File.WriteAllTextAsync(Path.Combine(o.Dir, "walk-controls.csv"),
            "control,instances,own_native_views,own_hidden_native_views,pages\n" + string.Concat(ControlTotals(rows).Select(c =>
                FormattableString.Invariant($"{c.Control},{c.Instances},{c.OwnNative},{c.OwnHidden},{c.Pages}\n"))));
        await File.WriteAllTextAsync(Path.Combine(o.Dir, "walk-depth.csv"), NativeDepth.ToCsv(Depths));
        await File.WriteAllTextAsync(Path.Combine(o.Dir, "walk-hidden.csv"),
            "owner_and_view,branches,native_views\n" + string.Concat(HiddenPartTotals(rows).Select(p =>
                FormattableString.Invariant($"\"{p.Part}\",{p.Branches},{p.Native}\n"))));
        await File.WriteAllTextAsync(Path.Combine(o.Dir, "walk-report.md"), Report(app, rows, o, walkClock.Elapsed, profiler, metrics.Seen) + retained.Markdown);
        await File.WriteAllTextAsync(Path.Combine(o.Dir, "walk-done"), $"{rows.Count} visits\n");
    }

    // Each pass-1 stop's native depth census (walk-depth.csv).
    static readonly List<(string Stop, NativeDepth.Census Census)> Depths = [];

    static async Task<WalkRow> VisitAsync(WalkStop stop, int index, int pass, Heartbeat beat, VisitMetrics metrics, WalkOptions o, Func<int> exceptions, double atSeconds)
    {
        var note = stop.Note?.Invoke();
        var meter = beat.Begin();
        var allocated = GC.GetTotalAllocatedBytes(precise: false);
        var gc0 = GC.CollectionCount(0);
        var gc1 = GC.CollectionCount(1);
        var gc2 = GC.CollectionCount(2);
        var thrown = exceptions();
        var start = beat.Now;
        double navigated = 0, loaded = 0, quiet = 0, scrollStall = 0;
        string? error = null;
        var census = TreeCensus.Empty;
        metrics.Begin();
        try
        {
            await stop.Navigate();
            navigated = beat.Now - start;
            // Navigation can return before the app has built the stop, so wait for its root and its Loaded state.
            Element? root;
            while (((root = stop.Root()) is null || root is VisualElement { IsLoaded: false }) && beat.Now - start < 10_000)
                await Task.Delay(4);
            if (root is null || root is VisualElement { IsLoaded: false }) throw new TimeoutException("the stop did not load within 10 s");
            loaded = beat.Now - start;
            quiet = await WaitForQuietAsync(beat, start) - start;
            if (o.Scroll) scrollStall = await ScrollThroughAsync(root, beat);
            if (o.SettleMs > 0) await Task.Delay(o.SettleMs);
            census = TreeCensus.Of(root);
            if (pass == 1) Depths.Add((stop.Title, NativeDepth.Of(root)));
        }
        catch (Exception ex)
        {
            error = $"{ex.GetType().Name}: {ex.Message}";
            File.AppendAllText(Path.Combine(o.Dir, "walk-exceptions.txt"), $"{stop.Route} (pass {pass}): {ex}\n\n");
        }
        beat.End(meter);
        var work = metrics.End();
        return new WalkRow(
            pass, index, stop.Category, stop.Title, stop.Route, atSeconds,
            navigated, loaded, quiet, meter.MaxGapMs, meter.StalledMs, scrollStall,
            (GC.GetTotalAllocatedBytes(precise: false) - allocated) / 1048576.0,
            GC.CollectionCount(0) - gc0, GC.CollectionCount(1) - gc1, GC.CollectionCount(2) - gc2,
            exceptions() - thrown,
            // After a full collection (outside the measured window), so growth is what the stop keeps, not garbage.
            GC.GetTotalMemory(forceFullCollection: true) / 1048576.0,
            Environment.WorkingSet / 1048576.0,
            note,
            error,
            census,
            work);
    }

    /// <summary>Waits until the main thread has had no stall for <paramref name="quietMs"/> and returns when the last stall ended (or <paramref name="from"/>).</summary>
    static async Task<double> WaitForQuietAsync(Heartbeat beat, double from, double quietMs = 250, double capMs = 15_000)
    {
        while (true)
        {
            await Task.Delay(20);
            var busyUntil = Math.Max(from, beat.LastStallEnd);
            if (beat.Now - busyUntil >= quietMs || beat.Now - from >= capMs) return busyUntil;
        }
    }

    /// <summary>Scrolls the stop's main vertical scroller to the bottom a screen at a time; returns the longest stall meanwhile.</summary>
    static async Task<double> ScrollThroughAsync(Element root, Heartbeat beat)
    {
        var height = (root as VisualElement)?.Height ?? 0;
        var scroll = (root as ContentPage)?.Content as ScrollView
            ?? ((IVisualTreeElement)root).GetVisualTreeDescendants().OfType<ScrollView>()
                .FirstOrDefault(s => s.Orientation != ScrollOrientation.Horizontal && s.Height >= height / 2);
        if (scroll is null || scroll.Height <= 0) return 0;
        var meter = beat.Begin();
        var max = scroll.ContentSize.Height - scroll.Height;
        for (double y = 0; y < max - 1;)
        {
            y = Math.Min(y + scroll.Height * 0.8, max);
            await scroll.ScrollToAsync(0, y, animated: false);
            await Task.Delay(50);
        }
        await WaitForQuietAsync(beat, beat.Now);
        await scroll.ScrollToAsync(0, 0, animated: false);
        beat.End(meter);
        return meter.MaxGapMs;
    }

    static string Report(WalkApp app, List<WalkRow> rows, WalkOptions o, TimeSpan elapsed, string profiler, bool metricsSeen)
    {
        var config =
#if DEBUG
            "Debug";
#else
            "Release";
#endif
        var sb = new StringBuilder();
        sb.AppendLine(CultureInfo.InvariantCulture, $"# {app.Name} walk {DateTime.Now:yyyy-MM-dd HH:mm}");
        sb.AppendLine();
        sb.AppendLine(CultureInfo.InvariantCulture, $"{rows.Count} visits ({rows.Select(r => r.Route + "|" + r.Title).Distinct().Count()} stops x {o.Passes} pass(es)) in {elapsed.TotalSeconds:0.0} s. {config} build, {DeviceInfo.Platform} {DeviceInfo.VersionString}, .NET {Environment.Version}. " +
            $"Profiler: {profiler}{(o.Scroll ? ", pages scrolled" : "")}.");
        sb.AppendLine();
        sb.AppendLine("Times are from the start of navigation. *Quiet* is when the main thread last stalled (50 ms or more) before going quiet for 250 ms; " +
            "*stalled* sums the time lost to stalls; *alloc* counts managed allocations while the stop was shown. *At* is when the stop started, in seconds since launch " +
            $"(the time axis of a dotTrace Timeline snapshot). {app.RevisitNote}");
        var errors = rows.Where(r => r.Error is not null).ToList();
        if (errors.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("## Errors");
            foreach (var r in errors) sb.AppendLine(CultureInfo.InvariantCulture, $"- {r.Title} (pass {r.Pass}): {r.Error}");
        }
        Table(sb, "Slowest to go quiet", rows.OrderByDescending(r => r.QuietMs), r => $"{r.QuietMs:0} ms");
        Table(sb, "Longest main-thread stall", rows.OrderByDescending(r => r.MaxStallMs), r => $"{r.MaxStallMs:0} ms");
        Table(sb, "Most time stalled", rows.OrderByDescending(r => r.StalledMs), r => $"{r.StalledMs:0} ms");
        Table(sb, "Most allocated", rows.OrderByDescending(r => r.AllocMB), r => $"{r.AllocMB:0.0} MB, GC {r.Gen0}/{r.Gen1}/{r.Gen2}");
        if (o.Scroll) Table(sb, "Longest stall while scrolling", rows.OrderByDescending(r => r.ScrollStallMs), r => $"{r.ScrollStallMs:0} ms");
        Table(sb, "Most first-chance exceptions", rows.Where(r => r.Exceptions > 0).OrderByDescending(r => r.Exceptions), r => $"{r.Exceptions}");
        Table(sb, "Largest visual trees", rows.OrderByDescending(r => r.Tree.Elements),
            r => $"{r.Tree.Elements} elements, {r.Tree.NativeViews} native views ({r.Tree.TopTypes})");
        ControlTable(sb, rows);
        if (metricsSeen)
        {
            Table(sb, "Most Carbon layout passes", rows.OrderByDescending(r => r.Work.Measures + r.Work.Arranges),
                r => $"{r.Work.Measures} measures, {r.Work.Arranges} arranges (most measured: {r.Work.MostMeasured})");
            Table(sb, "Most Carbon draw, visuals and rebuild time", rows.OrderByDescending(r => r.Work.ExclusiveMs),
                r => $"{r.Work.ExclusiveMs:0} ms: {r.Work.Draws} draws, {r.Work.Visuals} visuals, {r.Work.Rebuilds} rebuilds ({r.Work.Busiest})");
        }
        else
        {
            sb.AppendLine().AppendLine("No Maui.Carbon metrics arrived: the build trimmed them (set MetricsSupport=true).");
        }
        var growth = rows.Zip(rows.Skip(1), (a, b) => (Row: b, Growth: b.HeapMB - a.HeapMB));
        Table(sb, "Largest managed heap growth", growth.OrderByDescending(g => g.Growth).Select(g => g.Row),
            r => $"+{growth.First(g => g.Row == r).Growth:0.0} MB (heap {r.HeapMB:0} MB)");
        if (rows.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine(CultureInfo.InvariantCulture, $"End of walk: managed heap {rows[^1].HeapMB:0} MB, working set {rows[^1].WorkingSetMB:0} MB.");
        }
        return sb.ToString();
    }

    /// <summary>Carbon controls ranked by the native views they build across the walk's first pass.</summary>
    static IEnumerable<(string Control, int Instances, int OwnNative, int OwnHidden, int Pages)> ControlTotals(IEnumerable<WalkRow> rows) =>
        rows.Where(r => r.Pass == 1)
            .SelectMany(r => r.Tree.Controls.Select(c => (Control: c.Key, c.Value.Instances, c.Value.OwnNative, c.Value.OwnHidden)))
            .GroupBy(c => c.Control)
            .Select(g => (g.Key, g.Sum(c => c.Instances), g.Sum(c => c.OwnNative), g.Sum(c => c.OwnHidden), g.Count()))
            .OrderByDescending(c => c.Item3);

    static void ControlTable(StringBuilder sb, List<WalkRow> rows)
    {
        var totals = ControlTotals(rows).Take(25).ToList();
        if (totals.Count == 0) return;
        var all = rows.Where(r => r.Pass == 1).Sum(r => r.Tree.NativeViews);
        var hidden = rows.Where(r => r.Pass == 1).Sum(r => r.Tree.HiddenNative);
        sb.AppendLine().AppendLine("## Native views by Carbon control").AppendLine();
        sb.AppendLine(CultureInfo.InvariantCulture, $"Each native view costs layout, memory and creation time on the main thread. {all} native views across the pages, {hidden} of them hidden (IsVisible false here or above); " +
            $"*own* counts the views a control builds itself, not those of Carbon controls nested in it.").AppendLine();
        sb.AppendLine("| Control | Instances | Own native views | Per instance | Of them hidden | Share | Pages |").AppendLine("|---|---:|---:|---:|---:|---:|---:|");
        foreach (var c in totals)
            sb.AppendLine(CultureInfo.InvariantCulture, $"| {c.Control} | {c.Instances} | {c.OwnNative} | {(double)c.OwnNative / c.Instances:0.0} | {c.OwnHidden} | {100.0 * c.OwnNative / Math.Max(1, all):0.0}% | {c.Pages} |");
        var hiddenTop = ControlTotals(rows).OrderByDescending(c => c.OwnHidden).Take(12).Where(c => c.OwnHidden > 0).ToList();
        if (hiddenTop.Count > 0)
        {
            sb.AppendLine().AppendLine("Most hidden native views (built but not shown; candidates for creating on demand):").AppendLine();
            foreach (var c in hiddenTop)
                sb.AppendLine(CultureInfo.InvariantCulture, $"- {c.Control}: {c.OwnHidden} hidden of {c.OwnNative} ({(double)c.OwnHidden / c.Instances:0.0} per instance)");
        }
        var parts = HiddenPartTotals(rows).Take(30).ToList();
        if (parts.Count > 0)
        {
            sb.AppendLine().AppendLine("Hidden branches by the control that holds them (a hidden view and everything under it):").AppendLine();
            sb.AppendLine("| Owner > hidden view | Branches | Native views |").AppendLine("|---|---:|---:|");
            foreach (var p in parts) sb.AppendLine(CultureInfo.InvariantCulture, $"| {p.Part} | {p.Branches} | {p.Native} |");
        }
    }

    static IEnumerable<(string Part, int Branches, int Native)> HiddenPartTotals(IEnumerable<WalkRow> rows) =>
        rows.Where(r => r.Pass == 1)
            .SelectMany(r => r.Tree.HiddenParts)
            .GroupBy(p => p.Key)
            .Select(g => (g.Key, g.Sum(p => p.Value.Branches), g.Sum(p => p.Value.Native)))
            .OrderByDescending(p => p.Item3);

    static void Table(StringBuilder sb, string title, IEnumerable<WalkRow> ordered, Func<WalkRow, string> value)
    {
        var top = ordered.Take(15).ToList();
        if (top.Count == 0) return;
        sb.AppendLine();
        sb.AppendLine(CultureInfo.InvariantCulture, $"## {title}");
        sb.AppendLine();
        sb.AppendLine("| Page | Category | Pass | At | Value |");
        sb.AppendLine("|---|---|---|---|---|");
        foreach (var r in top)
            sb.AppendLine(CultureInfo.InvariantCulture, $"| {r.Title}{(r.Note is null ? "" : $" ({r.Note})")} | {r.Category} | {r.Pass} | {r.AtSeconds:0.0} s | {value(r)} |");
    }

    /// <summary>
    /// Asks dotMemory for snapshots through its service messages: the profile script starts dotmemory with
    /// <c>--service-input</c> on the requests file and <c>--service-output</c> into app.log, where dotMemory confirms each one.
    /// </summary>
    /// <remarks>
    /// As of dotMemory 2026.3 this takes no snapshot of the Mac Catalyst app: whether it is controlled by messages or by
    /// JetBrains.Profiler.Api, the profiler inside the app closes its connection about a second after start-up (Debug and
    /// Release alike; dotTrace's Sampling mode does the same, and <c>dotmemory get-snapshot</c> cannot attach), while a plain
    /// net11.0 console app profiles normally. The walk notices the disconnect, skips the snapshots and says so in the report.
    /// </remarks>
    sealed class DotMemoryControl(string requests, string log)
    {
        public bool Connected { get; private set; }
        public int Requested { get; private set; }
        public int Saved { get; private set; }

        public static DotMemoryControl? FromEnvironment() =>
            Environment.GetEnvironmentVariable("CARBON_WALK_DOTMEMORY_REQUESTS") is { Length: > 0 } requests &&
            Environment.GetEnvironmentVariable("CARBON_WALK_DOTMEMORY_LOG") is { Length: > 0 } log
                ? new DotMemoryControl(requests, log)
                : null;

        public async Task<bool> WaitConnectedAsync() => Connected = await WaitForAsync("connected", 0, TimeSpan.FromSeconds(30));

        public void CollectAllocations() => Send("collect-allocations-on");

        /// <summary>Requests a snapshot and waits for dotMemory to confirm it, so taking it is not charged to the next page.</summary>
        public async Task SnapshotAsync(string name)
        {
            var before = Count("snapshot-saved");
            Requested++;
            Send("get-snapshot", $"{{\"name\": \"{name}\"}}");
            if (await WaitForAsync("snapshot-saved", before, TimeSpan.FromMinutes(3))) Saved++;
        }

        /// <summary>Whether dotMemory has said it lost the app (on Mac Catalyst it does about a second after start-up).</summary>
        public bool Disconnected { get; private set; }

        async Task<bool> WaitForAsync(string message, int seen, TimeSpan timeout)
        {
            var clock = Stopwatch.StartNew();
            while (Count(message) <= seen)
            {
                if (Disconnected = Log().Contains("Profiler disconnected.", StringComparison.Ordinal)) return false;
                if (clock.Elapsed > timeout) return false;
                await Task.Delay(250);
            }
            return true;
        }

        // A message is '##dotMemory' and a JSON array, on a line of its own.
        void Send(string message, string? properties = null) =>
            File.AppendAllText(requests, $"##dotMemory[\"{message}\"{(properties is null ? "" : ", " + properties)}]\n");

        int Count(string message)
        {
            var text = Log();
            var needle = $"##dotMemory[\"{message}\"";
            var n = 0;
            for (var i = text.IndexOf(needle, StringComparison.Ordinal); i >= 0; i = text.IndexOf(needle, i + needle.Length, StringComparison.Ordinal)) n++;
            return n;
        }

        string Log()
        {
            try
            {
                using var stream = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                return new StreamReader(stream).ReadToEnd();
            }
            catch (IOException)
            {
                return "";
            }
        }
    }

    /// <summary>
    /// Finds what the walk leaves alive. Every element of every stop is tracked weakly (once, at the first stop it is seen
    /// at); at the end, after full collections, the elements still alive but no longer in a window are reported, grouped by
    /// the detached subtree that holds them. A subtree whose parent is still in a window is kept by that view (often on
    /// purpose: a closed modal's content, a cached panel). A subtree with no parent in a window is kept by something
    /// outside the visual tree (a static, an event subscription, a native peer): the place to look for leaks.
    /// </summary>
    sealed class RetentionCheck
    {
        sealed record Seen(int Pass, string Stop);

        readonly ConditionalWeakTable<Element, Seen> _seen = new();
        readonly List<WeakReference<Element>> _tracked = [];

        public void Track(Element? root, int pass, string stop)
        {
            if (root is null) return;
            var stack = new Stack<Element>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                var e = stack.Pop();
                if (!_seen.TryGetValue(e, out _))
                {
                    _seen.Add(e, new Seen(pass, stop));
                    _tracked.Add(new WeakReference<Element>(e));
                }
                if (e is IVisualTreeElement tree)
                    foreach (var child in tree.GetVisualChildren())
                        if (child is Element c) stack.Push(c);
            }
        }

        static bool InWindow(Element e) => e is VisualElement v ? v.Window is not null : e.Parent is { } p && InWindow(p);

        public async Task<(string Csv, string Markdown)> CollectAsync()
        {
            // Let removed views finish disconnecting (handlers go on the next dispatcher turns), then collect fully.
            for (var i = 0; i < 3; i++)
            {
                await Task.Delay(300);
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
            }
            var groups = new Dictionary<Element, List<Element>>(ReferenceEqualityComparer.Instance);
            var alive = 0;
            foreach (var weak in _tracked)
            {
                if (!weak.TryGetTarget(out var e)) continue;
                alive++;
                if (InWindow(e)) continue;
                var top = e;
                while (top.Parent is { } parent && !InWindow(parent)) top = parent;
                if (!groups.TryGetValue(top, out var members)) groups[top] = members = [];
                members.Add(e);
            }
            var rows = groups
                .Select(g =>
                {
                    var seen = _seen.TryGetValue(g.Key, out var s) ? s : new Seen(0, "?");
                    var holder = g.Key.Parent is { } p ? p.GetType().Name : "nothing in a window";
                    var carbon = g.Value.Count(m => m.GetType().Assembly == typeof(CdsControl).Assembly);
                    var handled = g.Value.Count(m => m is VisualElement { Handler: not null });
                    var types = string.Join(", ", g.Value.GroupBy(m => m.GetType().Name).OrderByDescending(t => t.Count()).Take(4).Select(t => $"{t.Key} {t.Count()}"));
                    return (Stop: seen.Stop, seen.Pass, Root: g.Key.GetType().Name, Holder: holder, Count: g.Value.Count, Carbon: carbon, Handled: handled, Types: types);
                })
                .OrderByDescending(r => r.Count)
                .ToList();
            var heap = GC.GetTotalMemory(forceFullCollection: true) / 1048576.0;

            var csv = new StringBuilder("stop,pass,detached_root,held_by,elements,carbon_elements,with_handler,types\n");
            foreach (var r in rows)
                csv.AppendLine(CultureInfo.InvariantCulture, $"\"{r.Stop}\",{r.Pass},{r.Root},\"{r.Holder}\",{r.Count},{r.Carbon},{r.Handled},\"{r.Types}\"");

            var md = new StringBuilder();
            md.AppendLine().AppendLine("## Kept alive after leaving the window").AppendLine();
            md.AppendLine(CultureInfo.InvariantCulture, $"After full collections: {_tracked.Count} elements tracked, {alive} still alive, {rows.Sum(r => r.Count)} of them out of every window, in {rows.Count} detached subtrees; managed heap {heap:0} MB. Held by *nothing in a window* means something outside the visual tree keeps it (a static, an event, a native peer).").AppendLine();
            md.AppendLine("| First seen at | Pass | Detached root | Held by | Elements | Carbon | With a handler | Most common |").AppendLine("|---|---:|---|---|---:|---:|---:|---|");
            foreach (var r in rows.Take(40))
                md.AppendLine(CultureInfo.InvariantCulture, $"| {r.Stop} | {r.Pass} | {r.Root} | {r.Holder} | {r.Count} | {r.Carbon} | {r.Handled} | {r.Types} |");
            return (csv.ToString(), md.ToString());
        }
    }

    sealed record WalkOptions(string Dir, string? Category, string[]? Pages, int Passes, bool Scroll, int SettleMs);

    sealed record WalkRow(
        int Pass, int Index, string Category, string Title, string Route, double AtSeconds,
        double NavigateMs, double LoadedMs, double QuietMs, double MaxStallMs, double StalledMs, double ScrollStallMs,
        double AllocMB, int Gen0, int Gen1, int Gen2, int Exceptions, double HeapMB, double WorkingSetMB, string? Note, string? Error,
        TreeCensus Tree, WorkSummary Work)
    {
        public static string ToCsv(IEnumerable<WalkRow> rows)
        {
            var sb = new StringBuilder("pass,index,category,title,route,at_s,navigate_ms,loaded_ms,quiet_ms,max_stall_ms,stalled_ms,scroll_stall_ms,alloc_mb,gen0,gen1,gen2,exceptions,heap_mb,working_set_mb,note,error," +
                "elements,native_views,hidden_native_views,top_types,draws,draw_ms,visuals,visuals_ms,measures,arranges,rebuilds,rebuild_ms,busiest,most_measured\n");
            foreach (var r in rows)
            {
                sb.AppendLine(string.Join(',',
                    r.Pass.ToString(CultureInfo.InvariantCulture), r.Index.ToString(CultureInfo.InvariantCulture), r.Category, Quote(r.Title), r.Route,
                    r.AtSeconds.ToString("0.000", CultureInfo.InvariantCulture), F(r.NavigateMs), F(r.LoadedMs), F(r.QuietMs), F(r.MaxStallMs), F(r.StalledMs), F(r.ScrollStallMs),
                    r.AllocMB.ToString("0.00", CultureInfo.InvariantCulture),
                    r.Gen0.ToString(CultureInfo.InvariantCulture), r.Gen1.ToString(CultureInfo.InvariantCulture), r.Gen2.ToString(CultureInfo.InvariantCulture),
                    r.Exceptions.ToString(CultureInfo.InvariantCulture),
                    r.HeapMB.ToString("0.0", CultureInfo.InvariantCulture), r.WorkingSetMB.ToString("0.0", CultureInfo.InvariantCulture),
                    Quote(r.Note), Quote(r.Error),
                    I(r.Tree.Elements), I(r.Tree.NativeViews), I(r.Tree.HiddenNative), Quote(r.Tree.TopTypes),
                    I(r.Work.Draws), F(r.Work.DrawMs), I(r.Work.Visuals), F(r.Work.VisualsMs), I(r.Work.Measures), I(r.Work.Arranges),
                    I(r.Work.Rebuilds), F(r.Work.RebuildMs), Quote(r.Work.Busiest), Quote(r.Work.MostMeasured)));
            }
            return sb.ToString();
        }

        static string F(double ms) => ms.ToString("0", CultureInfo.InvariantCulture);

        static string I(long n) => n.ToString(CultureInfo.InvariantCulture);

        static string Quote(string? s) => s is null ? "" : "\"" + s.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    }

    /// <summary>The stop's visual tree once it has settled: every element, those with a native view, and the commonest types.</summary>
    /// <remarks>
    /// <see cref="Controls"/> holds, per Carbon control type on the page, its instances and the native views they build
    /// themselves: their subtree's native views minus those of nested Carbon controls (and of a content view's content).
    /// </remarks>
    sealed record TreeCensus(
        int Elements, int NativeViews, int HiddenNative, string TopTypes,
        IReadOnlyDictionary<string, (int Instances, int OwnNative, int OwnHidden)> Controls,
        IReadOnlyDictionary<string, (int Branches, int Native)> HiddenParts)
    {
        public static readonly TreeCensus Empty = new(0, 0, 0, "", new Dictionary<string, (int, int, int)>(), new Dictionary<string, (int, int)>());

        public static TreeCensus Of(Element root)
        {
            var elements = 0;
            var native = 0;
            var types = new Dictionary<string, int>(StringComparer.Ordinal);
            var hiddenNative = 0;
            var controls = new Dictionary<string, (int Instances, int OwnNative, int OwnHidden)>(StringComparer.Ordinal);
            // A hidden branch's root, by the Carbon control that holds it ("CdsButton > CdsIcon"), with its native views.
            var hiddenParts = new Dictionary<string, (int Branches, int Native)>(StringComparer.Ordinal);

            // Returns the native views (all, and those hidden by IsVisible here or above) of e's subtree that belong to no
            // nested Carbon control. A hidden view still has its native view: these are the ones lazy creation would save.
            (int All, int Hidden, int Total) Visit(IVisualTreeElement e, bool hiddenAbove, string owner)
            {
                elements++;
                var hidden = hiddenAbove || e is VisualElement { IsVisible: false };
                var isNative = e is IElement { Handler.PlatformView: not null };
                var mine = isNative ? 1 : 0;
                var mineHidden = isNative && hidden ? 1 : 0;
                native += mine;
                hiddenNative += mineHidden;
                var type = e.GetType();
                types[type.Name] = types.GetValueOrDefault(type.Name) + 1;
                var total = isNative ? 1 : 0;
                var childOwner = IsCarbon(e) ? type.Name : owner;
                foreach (var child in e.GetVisualChildren())
                {
                    var below = Visit(child, hidden, childOwner);
                    total += below.Total;
                    if (!IsCarbon(child))
                    {
                        mine += below.All;
                        mineHidden += below.Hidden;
                    }
                }
                if (IsCarbon(e))
                {
                    var c = controls.GetValueOrDefault(type.Name);
                    controls[type.Name] = (c.Instances + 1, c.OwnNative + mine, c.OwnHidden + mineHidden);
                }
                if (hidden && !hiddenAbove && total > 0)
                {
                    var key = $"{(owner.Length == 0 ? "(page)" : owner)} > {type.Name}";
                    var h = hiddenParts.GetValueOrDefault(key);
                    hiddenParts[key] = (h.Branches + 1, h.Native + total);
                }
                return (mine, mineHidden, total);
            }

            // A Carbon control's own native views: types from the Maui.Carbon library, not the app's or MAUI's.
            static bool IsCarbon(IVisualTreeElement e) => e.GetType().Assembly == typeof(CdsControl).Assembly;

            Visit(root, false, "");
            var top = string.Join(", ", types.OrderByDescending(t => t.Value).Take(4).Select(t => $"{t.Key} {t.Value}"));
            return new TreeCensus(elements, native, hiddenNative, top, controls, hiddenParts);
        }
    }

    /// <summary>Totals of the Maui.Carbon meter (<see cref="CdsMetrics"/>) for one visit.</summary>
    sealed record WorkSummary(
        long Draws, double DrawMs, long Visuals, double VisualsMs, long Measures, long Arranges, long Rebuilds, double RebuildMs,
        string Busiest, string MostMeasured)
    {
        public static readonly WorkSummary Empty = new(0, 0, 0, 0, 0, 0, 0, 0, "", "");

        /// <summary>Draws, visuals and rebuilds: work that is not counted again in an ancestor.</summary>
        public double ExclusiveMs => DrawMs + VisualsMs + RebuildMs;
    }

    /// <summary>
    /// Listens to the Maui.Carbon meter and totals it per visit and component, as Relay's ExerciseMetrics does per step. The
    /// apps set MetricsSupport so optimized builds keep the instruments; with no listener they cost one flag check.
    /// </summary>
    sealed class VisitMetrics : IDisposable
    {
        sealed class Total
        {
            public long Count;
            public double Seconds;
        }

        readonly MeterListener _listener = new();
        volatile ConcurrentDictionary<(string Instrument, string Component), Total>? _visit;

        public VisitMetrics()
        {
            _listener.InstrumentPublished = (instrument, listener) =>
            {
                if (instrument.Meter.Name == CdsMetrics.MeterName) listener.EnableMeasurementEvents(instrument);
            };
            _listener.SetMeasurementEventCallback<double>(OnMeasurement);
            _listener.Start();
        }

        /// <summary>Whether any Carbon measurement arrived (none means the instruments were trimmed away).</summary>
        public bool Seen { get; private set; }

        void OnMeasurement(Instrument instrument, double seconds, ReadOnlySpan<KeyValuePair<string, object?>> tags, object? state)
        {
            Seen = true;
            if (_visit is not { } visit) return;
            var component = "";
            foreach (var tag in tags)
                if (tag.Key == CdsMetrics.ComponentTag) component = tag.Value as string ?? "";
            var total = visit.GetOrAdd((instrument.Name, component), static _ => new Total());
            lock (total)
            {
                total.Count++;
                total.Seconds += seconds;
            }
        }

        public void Begin() => _visit = new();

        public WorkSummary End()
        {
            var visit = _visit;
            _visit = null;
            if (visit is null || visit.IsEmpty) return WorkSummary.Empty;
            var rows = visit.Select(kv => (kv.Key.Instrument, kv.Key.Component, kv.Value.Count, Ms: kv.Value.Seconds * 1000)).ToList();
            long Count(string instrument) => rows.Where(r => r.Instrument == instrument).Sum(r => r.Count);
            double Ms(string instrument) => rows.Where(r => r.Instrument == instrument).Sum(r => r.Ms);
            string[] exclusive = [CdsMetrics.DrawDuration, CdsMetrics.VisualsDuration, CdsMetrics.RebuildDuration];
            var busiest = string.Join(", ", rows.Where(r => exclusive.Contains(r.Instrument) && r.Component.Length > 0)
                .GroupBy(r => r.Component).Select(g => (g.Key, Ms: g.Sum(r => r.Ms), Count: g.Sum(r => r.Count)))
                .OrderByDescending(g => g.Ms).Take(3).Select(g => $"{g.Key} {g.Ms:0} ms/{g.Count}"));
            var measured = string.Join(", ", rows.Where(r => r.Instrument == CdsMetrics.MeasureDuration && r.Component.Length > 0)
                .OrderByDescending(r => r.Count).Take(3).Select(r => $"{r.Component} {r.Count}"));
            return new WorkSummary(
                Count(CdsMetrics.DrawDuration), Ms(CdsMetrics.DrawDuration), Count(CdsMetrics.VisualsDuration), Ms(CdsMetrics.VisualsDuration),
                Count(CdsMetrics.MeasureDuration), Count(CdsMetrics.ArrangeDuration), Count(CdsMetrics.RebuildDuration), Ms(CdsMetrics.RebuildDuration),
                busiest, measured);
        }

        public void Dispose() => _listener.Dispose();
    }

    /// <summary>
    /// A main-thread timer that ticks every 8 ms. A gap of 50 ms or more between ticks is a stall: the main thread was busy
    /// (layout, measuring, handler creation, GC) and could not render.
    /// </summary>
    sealed class Heartbeat
    {
        const double StallMs = 50;
        const double FrameMs = 1000.0 / 60;
        readonly Stopwatch _clock = Stopwatch.StartNew();
        readonly IDispatcherTimer _timer;
        readonly List<StallMeter> _meters = [];
        double _last;

        public Heartbeat(IDispatcher dispatcher)
        {
            _timer = dispatcher.CreateTimer();
            _timer.Interval = TimeSpan.FromMilliseconds(8);
            _timer.Tick += OnTick;
            _last = Now;
            _timer.Start();
        }

        public double Now => _clock.Elapsed.TotalMilliseconds;

        /// <summary>When the latest stall ended, in <see cref="Now"/> time.</summary>
        public double LastStallEnd { get; private set; }

        public StallMeter Begin()
        {
            var meter = new StallMeter();
            _meters.Add(meter);
            return meter;
        }

        public void End(StallMeter meter) => _meters.Remove(meter);

        public void Stop() => _timer.Stop();

        void OnTick(object? sender, EventArgs e)
        {
            var now = Now;
            var gap = now - _last;
            _last = now;
            if (gap >= StallMs) LastStallEnd = now;
            foreach (var m in _meters)
            {
                m.MaxGapMs = Math.Max(m.MaxGapMs, gap);
                if (gap >= StallMs) m.StalledMs += gap - FrameMs;
            }
        }
    }

    sealed class StallMeter
    {
        public double MaxGapMs { get; set; }
        public double StalledMs { get; set; }
    }
}
