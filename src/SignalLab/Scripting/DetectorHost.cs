using MathemaSharp.TimeSeries;
using SignalLab.Core;

namespace SignalLab.Scripting;

/// <summary>A score series computed by a detector, with its thresholds, so that the UI can draw it.</summary>
public sealed record ScoreSeries(string Signal, double[] Times, double[] Values, double Enter, double Exit);

/// <summary>An alarm as the detector reported it, translated from sample indices to times.</summary>
public sealed record Detection(string Signal, string Severity, string Message, double Start, double End, double PeakTime, double PeakValue, double PeakScore, bool Active);

/// <summary>
/// The <c>detect</c> object of a detector script, in Python and in C#. The script reads the series received so far, computes
/// scores with MathemaSharp, applies hysteresis and reports the alarms.
/// </summary>
public sealed class DetectorHost
{
    /// <summary>When the queue has dropped old samples, alarms this close to its beginning are not reliable.</summary>
    private const int Warmup = 500;

    private readonly IReadOnlyDictionary<string, SeriesData> snapshot;
    private readonly bool trimmed;

    internal DetectorHost(TimeSeriesStore store)
    {
        snapshot = store.Snapshot();
        trimmed = store.AnyTrimmed;
    }

    internal List<Detection> Detections { get; } = [];
    internal List<ScoreSeries> Scores { get; } = [];

    public string[] signals => [.. snapshot.Keys];

    public bool has(string signal) => snapshot.ContainsKey(signal);

    public double[] values(string signal) => has(signal) ? snapshot[signal].Values : [];

    public double[] times(string signal) => has(signal) ? snapshot[signal].Times : [];

    /// <summary>Publishes a score to the UI. <paramref name="scores"/> is aligned with the values of the signal.</summary>
    public void score(string signal, double[] scores, double enter, double exit)
    {
        if (has(signal) && scores.Length == values(signal).Length)
            Scores.Add(new ScoreSeries(signal, times(signal), scores, enter, exit));
    }

    /// <summary>Reports an alarm. <paramref name="e"/> comes from hysteresis on a score aligned with the signal.</summary>
    public void alarm(string signal, OutlierEvent<double> e, string severity, string message)
    {
        if (!has(signal) || e.End >= values(signal).Length || (trimmed && e.Start < Warmup)) return;
        var t = times(signal);
        Detections.Add(new Detection(signal, severity.ToLowerInvariant(), message, t[e.Start], t[e.End], t[e.Peak], values(signal)[e.Peak], e.PeakScore, e.Active));
    }
}
