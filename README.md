# SignalLab

A time series laboratory in one Blazor Server application (.NET 11): write a signal simulator, publish it on MQTT, detect the
outliers with [MàthemaSharp](https://github.com/marcoparenzan/MathemaSharp), watch KPIs and alarms. Simulators and detectors are
scripts, in [PySharp](https://github.com/marcoparenzan/PySharp) (Python), C# or
[MatSharp](https://github.com/marcoparenzan/MatSharp) (MATLAB/Octave), edited in the browser, with a file explorer per
scenario. The chart is the `TimeSeriesChart` component of [PlotSharp](https://github.com/marcoparenzan/PlotSharp). Styled with
Tailwind CSS.

**Live demo: <https://signallab-marcoparenzan.azurewebsites.net>** (no assistant there, slower than a local run, and one
simulation shared by all visitors).

![Dashboard](images/dashboard.png)

## Install and run

Requirement: the .NET 11 SDK. Nothing else: no Python, no MQTT broker, no database.

```sh
dotnet run --project src/SignalLab -c Release
```

Open <http://localhost:5280>, choose a scenario, press **Play**. Details and the optional assistant: [USAGE.md](USAGE.md).

> The ScienceSharp packages come from <https://nuget.marcoparenzan.com> (see [NuGet.Config](NuGet.Config)).

> **The application runs whatever code is typed in its editor, with the rights of your user, and has no authentication.** It
> listens on `localhost` only by default. The live demo is open on purpose; do not expose your own copy to a network unless
> you accept that anyone who reaches it can run code on that machine.

## Scenarios

| Scenario | Signals | Injected anomalies | Technique |
|---|---|---|---|
| Photovoltaic plant | irradiance, DC current and voltage, AC power | arcing connector, lost string, inverter trip | robust z-score of the residual from the physical model |
| Production line | current, vibration, temperature, running, pieces, scrap | jam, bearing wear, overheating (with OEE and stops) | robust z-score, CUSUM, limit with hysteresis |
| Building absorption | current, voltage, power over four days | inrush peaks, load left on at night, voltage sag | seasonal score, robust z-score |

## Documents

[Article (Italian)](ARTICOLO.md) · [Usage](USAGE.md) · [Architecture](ARCHITECTURE.md) · [Roadmap](ROADMAP.md) · [Open points](OPENPOINTS.md)

Licence: MIT, Copyright (c) 2026 Marco Parenzan. The chart uses Apache ECharts (Apache-2.0), included in `PlotSharp.Blazor`.
