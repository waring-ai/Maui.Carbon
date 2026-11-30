using System.Collections.Concurrent;
using System.Diagnostics.Metrics;

namespace Maui.Carbon.Daylight;

/// <summary>One instrument and component pair: its measurements since the last <see cref="MeterTally.Window"/>, and totals.</summary>
public sealed class MeterSeries(string instrument, string component)
{
    public string Instrument { get; } = instrument;
    public string Component { get; } = component;
    public long Count { get; internal set; }
    public double TotalMs { get; internal set; }
    public double MaxMs { get; internal set; }
    public long WindowCount { get; internal set; }
    public double WindowMs { get; internal set; }
    public double WindowMaxMs { get; internal set; }
    internal readonly List<double> Recent = [];
    public double MeanMs => Count == 0 ? 0 : TotalMs / Count;

    /// <summary>The 95th percentile of the most recent 512 measurements.</summary>
    public double P95Ms
    {
        get
        {
            if (Recent.Count == 0) return 0;
            var sorted = Recent.ToArray();
            System.Array.Sort(sorted);
            return sorted[(int)Math.Min(sorted.Length - 1, Math.Ceiling(sorted.Length * .95) - 1)];
        }
    }
}

/// <summary>
/// Listens to a meter's duration histograms (Maui.Carbon reports seconds, tagged with the component) and keeps totals
/// per instrument and component, plus a window the app reads and resets once a second. Measurements arrive on any thread.
/// </summary>
public sealed class MeterTally : IDisposable
{
    public const string ComponentTag = "carbon.component";
    readonly MeterListener _listener = new();
    readonly ConcurrentDictionary<(string, string), MeterSeries> _series = new();
    readonly object _gate = new();

    public MeterTally(string meterName)
    {
        _listener.InstrumentPublished = (instrument, listener) =>
        {
            if (instrument.Meter.Name == meterName) listener.EnableMeasurementEvents(instrument);
        };
        _listener.SetMeasurementEventCallback<double>((instrument, value, tags, _) => Record(instrument.Name, value, tags));
        _listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) => Record(instrument.Name, value, tags));
        _listener.SetMeasurementEventCallback<int>((instrument, value, tags, _) => Record(instrument.Name, value, tags));
        _listener.Start();
    }

    void Record(string instrument, double seconds, ReadOnlySpan<KeyValuePair<string, object?>> tags)
    {
        string component = "app";
        foreach (var tag in tags)
            if (tag.Key == ComponentTag) component = tag.Value?.ToString() ?? component;
        var series = _series.GetOrAdd((instrument, component), key => new MeterSeries(key.Item1, key.Item2));
        double ms = seconds * 1000;
        lock (_gate)
        {
            series.Count++; series.TotalMs += ms; series.MaxMs = Math.Max(series.MaxMs, ms);
            series.WindowCount++; series.WindowMs += ms; series.WindowMaxMs = Math.Max(series.WindowMaxMs, ms);
            if (series.Recent.Count == 512) series.Recent.RemoveAt(0);
            series.Recent.Add(ms);
        }
    }

    /// <summary>A copy of every series; with <paramref name="reset"/>, starts a new window.</summary>
    public MeterSeries[] Window(bool reset)
    {
        lock (_gate)
        {
            var copy = _series.Values.Select(s =>
            {
                var c = new MeterSeries(s.Instrument, s.Component)
                {
                    Count = s.Count, TotalMs = s.TotalMs, MaxMs = s.MaxMs,
                    WindowCount = s.WindowCount, WindowMs = s.WindowMs, WindowMaxMs = s.WindowMaxMs,
                };
                c.Recent.AddRange(s.Recent);
                if (reset) { s.WindowCount = 0; s.WindowMs = 0; s.WindowMaxMs = 0; }
                return c;
            }).ToArray();
            return copy;
        }
    }

    /// <summary>The total count and milliseconds of one instrument across components.</summary>
    public (long Count, double Ms) Total(string instrument)
    {
        lock (_gate)
            return _series.Values.Where(s => s.Instrument == instrument).Aggregate((0L, 0d), (t, s) => (t.Item1 + s.Count, t.Item2 + s.TotalMs));
    }

    public void Dispose() => _listener.Dispose();
}
