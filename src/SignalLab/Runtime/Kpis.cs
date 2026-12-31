using MathemaSharp.TimeSeries;
using SignalLab.Core;

namespace SignalLab.Runtime;

public sealed record Oee(double Availability, double Performance, double Quality, double Stops, double DowntimeSeconds)
{
    public double Value => Availability * Performance * Quality;
}

public sealed record Quality(int Detected, int Injected, double Precision, double Recall);

public sealed record KpiValue(string Label, double Value, string Unit);

public sealed record KpiSet(Oee? Oee, Quality Quality, IReadOnlyList<KpiValue> Scenario, int ActiveAlarms, int Alarms, double AlarmSeconds);

/// <summary>The numbers of the dashboard, computed from the store and the alarms.</summary>
public static class Kpis
{
    public static KpiSet Compute(Scenario scenario, TimeSeriesStore store, IReadOnlyList<Alarm> alarms)
    {
        var values = new List<KpiValue>();
        foreach (var kpi in scenario.Kpis)
        {
            if (store.Get(kpi.Signal) is not { Values.Length: > 0 } data) continue;
            var value = kpi.Aggregate.ToLowerInvariant() switch
            {
                "mean" => data.Values.Average(),
                "max" => data.Values.Max(),
                "min" => data.Values.Min(),
                "integralhours" => Integral(data) / 3600,
                _ => data.Values[^1],
            };
            values.Add(new KpiValue(kpi.Label, value, kpi.Unit));
        }
        return new KpiSet(ComputeOee(scenario, store), ComputeQuality(scenario, store, alarms), values,
            alarms.Count(a => a.Active), alarms.Count, Union(alarms.Select(a => (a.Start, a.End + scenario.StepSeconds))));
    }

    private static double Integral(SeriesData data)
    {
        var sum = 0.0;
        for (var i = 1; i < data.Times.Length; i++) sum += (data.Values[i] + data.Values[i - 1]) / 2 * (data.Times[i] - data.Times[i - 1]);
        return sum;
    }

    /// <summary>Total length covered by possibly overlapping intervals.</summary>
    private static double Union(IEnumerable<(double Start, double End)> intervals)
    {
        double total = 0, reach = double.NegativeInfinity;
        foreach (var (start, end) in intervals.OrderBy(i => i.Start))
        {
            if (end <= reach) continue;
            total += end - Math.Max(start, reach);
            reach = end;
        }
        return total;
    }

    private static Oee? ComputeOee(Scenario scenario, TimeSeriesStore store)
    {
        if (scenario.IdealCycleSeconds <= 0 || store.Get("line/running") is not { Values.Length: > 0 } running) return null;
        var runSamples = running.Values.Count(v => v >= 0.5);
        var runSeconds = runSamples * scenario.StepSeconds;
        var pieces = store.Get("line/pieces")?.Values.LastOrDefault() ?? 0;
        var scrap = store.Get("line/scrap")?.Values.LastOrDefault() ?? 0;
        var stops = 0;
        for (var i = 1; i < running.Values.Length; i++)
            if (running.Values[i] < 0.5 && running.Values[i - 1] >= 0.5) stops++;
        return new Oee(
            (double)runSamples / running.Values.Length,
            runSeconds > 0 ? Math.Min(1, pieces * scenario.IdealCycleSeconds / runSeconds) : 0,
            pieces > 0 ? 1 - scrap / pieces : 1,
            stops,
            (running.Values.Length - runSamples) * scenario.StepSeconds);
    }

    private static Quality ComputeQuality(Scenario scenario, TimeSeriesStore store, IReadOnlyList<Alarm> alarms)
    {
        var truths = store.Truths;
        double correct = 0, found = 0;
        foreach (var signal in alarms.Select(a => a.Signal).Concat(truths.Select(t => t.Signal)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var detected = alarms.Where(a => a.Signal.Equals(signal, StringComparison.OrdinalIgnoreCase)).Select(a => (a.Start, a.End)).ToList();
            var injected = truths.Where(t => t.Signal.Equals(signal, StringComparison.OrdinalIgnoreCase)).Select(t => (t.Start, t.End)).ToList();
            var (precision, recall) = OutlierEvents.Evaluate(detected, injected, scenario.ToleranceSeconds);
            correct += precision * detected.Count;
            found += recall * injected.Count;
        }
        return new Quality(alarms.Count, truths.Count, alarms.Count > 0 ? correct / alarms.Count : 1, truths.Count > 0 ? found / truths.Count : 1);
    }
}
