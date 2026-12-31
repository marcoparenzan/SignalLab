using System.Text.Json;
using System.Text.RegularExpressions;

namespace SignalLab.Core;

public sealed record SignalInfo(string Name, string Label, string Unit);

/// <summary>A scenario KPI computed on one signal. Aggregate: last, mean, max, min or integralHours.</summary>
public sealed record KpiInfo(string Label, string Signal, string Aggregate, string Unit);

/// <summary>A folder under <c>scenarios/</c>: <c>scenario.json</c> plus any number of scripts and files.</summary>
public sealed record Scenario
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    /// <summary>The script that Play runs, relative to the scenario folder.</summary>
    public string Simulator { get; init; } = "simulator.py";
    /// <summary>The script that watches the data.</summary>
    public string Detector { get; init; } = "detector.py";
    public double StartHour { get; init; }
    public double DurationHours { get; init; } = 24;
    public double StepSeconds { get; init; } = 30;
    public int Seed { get; init; } = 42;
    public double ToleranceSeconds { get; init; } = 120;
    /// <summary>Seconds per good piece at full speed; enables the OEE when the line signals are present.</summary>
    public double IdealCycleSeconds { get; init; }
    public SignalInfo[] Signals { get; init; } = [];
    public KpiInfo[] Kpis { get; init; } = [];

    public SignalInfo Info(string signal) => Signals.FirstOrDefault(s => s.Name.Equals(signal, StringComparison.OrdinalIgnoreCase))
        ?? new SignalInfo(signal, signal, "");
}

