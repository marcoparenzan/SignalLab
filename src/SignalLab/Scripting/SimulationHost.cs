using System.Diagnostics;
using SignalLab.Core;
using SignalLab.Messaging;

namespace SignalLab.Scripting;

/// <summary>
/// The <c>sim</c> object of a simulator script, in Python and in C#. Member names are lower case on purpose, so that the two
/// languages read the same. <see cref="step"/> advances the simulated clock, at <see cref="Speed"/> simulated seconds per second.
/// </summary>
public sealed class SimulationHost
{
    private readonly MqttBus bus;
    private readonly TimeSeriesStore store;
    private readonly string scenario;
    private readonly CancellationToken cancellation;
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly Random random;
    private readonly double startTime, endTime;
    private double paceOrigin, paceSimulated, speed;

    internal SimulationHost(Scenario scenario, MqttBus bus, TimeSeriesStore store, double speed, CancellationToken cancellation)
    {
        this.bus = bus;
        this.store = store;
        this.scenario = scenario.Id;
        this.cancellation = cancellation;
        this.speed = speed;
        random = new Random(scenario.Seed);
        dt = scenario.StepSeconds;
        startTime = time = scenario.StartHour * 3600;
        paceSimulated = startTime; // the pace counts from the start of the scenario
        endTime = startTime + scenario.DurationHours * 3600;
    }

    /// <summary>Simulated seconds since midnight of the first day.</summary>
    public double time { get; private set; }

    /// <summary>Share of the scenario already simulated, 0–1.</summary>
    internal double Progress => Math.Clamp((time - startTime) / (endTime - startTime), 0, 1);

    /// <summary>Real seconds still needed at the current speed; 0 when instant.</summary>
    internal double SecondsLeft => Speed > 0 ? Math.Max(0, endTime - time) / Speed : 0;

    /// <summary>Length of one step, in simulated seconds.</summary>
    public double dt { get; }

    /// <summary>Hour of the day, 0–24.</summary>
    public double hour => time / 3600 % 24;

    /// <summary>Day number, from 1.</summary>
    public int day => (int)(time / 86400) + 1;

    /// <summary>False when the scenario is over or Stop was pressed.</summary>
    public bool running => time < endTime && !cancellation.IsCancellationRequested;

    internal double Speed
    {
        get => Volatile.Read(ref speed);
        set { paceOrigin = clock.Elapsed.TotalSeconds; paceSimulated = time; Volatile.Write(ref speed, value); }
    }

    /// <summary>Publishes a sample of a signal at the current time, through MQTT.</summary>
    public void publish(string signal, double value)
    {
        cancellation.ThrowIfCancellationRequested();
        bus.Publish(scenario, signal, time, value, cancellation);
    }

    /// <summary>Declares that an anomaly starts now and lasts <paramref name="seconds"/>; detectors never see it.</summary>
    public void truth(string signal, string kind, double seconds) => store.AddTruth(new Truth(signal, kind, time, time + seconds));

    /// <summary>Gaussian noise with the given standard deviation; the seed is fixed by the scenario.</summary>
    public double noise(double sigma) => sigma * Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble());

    /// <summary>Uniform number in [0, 1).</summary>
    public double uniform() => random.NextDouble();

    /// <summary>True on the single step in which the clock passes the given time of day (hours) of the given day.</summary>
    public bool at(double hourOfDay, int onDay = 1)
    {
        var target = (onDay - 1) * 86400 + hourOfDay * 3600;
        return time >= target && time - dt < target;
    }

    /// <summary>True during the given period of the day.</summary>
    public bool during(double fromHour, double seconds, int onDay = 1)
    {
        var from = (onDay - 1) * 86400 + fromHour * 3600;
        return time >= from && time < from + seconds;
    }

    public void step()
    {
        cancellation.ThrowIfCancellationRequested();
        time += dt;
        var current = Speed;
        if (current <= 0) return; // as fast as possible
        var wait = paceOrigin + (time - paceSimulated) / current - clock.Elapsed.TotalSeconds;
        if (wait > 0.005 && cancellation.WaitHandle.WaitOne(TimeSpan.FromSeconds(Math.Min(wait, 1))))
            cancellation.ThrowIfCancellationRequested();
    }
}
