namespace SignalLab.Core;

public sealed record SeriesData(string Signal, double[] Times, double[] Values);

/// <summary>A period in which the simulator says it injected an anomaly. Only used to measure the detectors.</summary>
public sealed record Truth(string Signal, string Kind, double Start, double End);

/// <summary>The in-memory time series: one bounded queue per signal. Thread safe.</summary>
public sealed class TimeSeriesStore
{
    private sealed class Series
    {
        public readonly List<double> Times = [];
        public readonly List<double> Values = [];
        public bool Trimmed;
    }

    private readonly object gate = new();
    private readonly SortedDictionary<string, Series> series = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<Truth> truths = [];

    public int Capacity { get; init; } = 20_000;

    public long SampleCount { get; private set; }

    public void Add(string signal, double time, double value)
    {
        lock (gate)
        {
            if (!series.TryGetValue(signal, out var s)) series[signal] = s = new Series();
            s.Times.Add(time);
            s.Values.Add(value);
            SampleCount++;
            if (s.Times.Count <= Capacity) return;
            var drop = Capacity / 10;
            s.Times.RemoveRange(0, drop);
            s.Values.RemoveRange(0, drop);
            s.Trimmed = true;
        }
    }

    public void AddTruth(Truth truth) { lock (gate) truths.Add(truth); }

    public IReadOnlyList<Truth> Truths { get { lock (gate) return [.. truths]; } }

    public IReadOnlyList<string> Signals { get { lock (gate) return [.. series.Keys]; } }

    public bool AnyTrimmed { get { lock (gate) return series.Values.Any(s => s.Trimmed); } }

    public SeriesData? Get(string signal)
    {
        lock (gate)
            return series.TryGetValue(signal, out var s) ? new SeriesData(signal, [.. s.Times], [.. s.Values]) : null;
    }

    /// <summary>
    /// All the series cut at the last time that every signal has reached, so that sample i of two signals published together
    /// is the same instant.
    /// </summary>
    public IReadOnlyDictionary<string, SeriesData> Snapshot()
    {
        lock (gate)
        {
            var result = new Dictionary<string, SeriesData>(StringComparer.OrdinalIgnoreCase);
            if (series.Count == 0) return result;
            var horizon = series.Values.Min(s => s.Times[^1]);
            foreach (var (name, s) in series)
            {
                var count = s.Times.Count;
                while (count > 0 && s.Times[count - 1] > horizon) count--;
                result[name] = new SeriesData(name, [.. s.Times.Take(count)], [.. s.Values.Take(count)]);
            }
            return result;
        }
    }

    public void Clear()
    {
        lock (gate)
        {
            series.Clear();
            truths.Clear();
            SampleCount = 0;
        }
    }
}
