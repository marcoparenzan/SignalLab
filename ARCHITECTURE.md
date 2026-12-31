# Architecture

```
simulator script ──sim.publish──> MQTT publisher ──> broker (MQTTnet, in process) ──> listener ──> TimeSeriesStore
  (.py | .csx | .m)                                                                                    │ snapshot, every second
                                        Alarms <── merge <── detect.alarm <── detector script <───────┘
                                          │                                    (MathemaSharp.TimeSeries)
                           Blazor Server pages: dashboard, series (PlotSharp.Blazor), scripts (Monaco), assistant (Azure AI Foundry)
```

| Folder | Content |
|---|---|
| `Core` | time series store, scenario catalog |
| `Messaging` | broker, publisher and listener |
| `Scripting` | C# and MatSharp as CodeSharp languages (PySharp already is one), the `sim` and `detect` objects |
| `Runtime` | `LabService` (run, detection, alarms), KPIs |
| `Assistant`, `Components` | assistant and UI |
| `scenarios` | one folder per scenario: `scenario.json` (with the default simulator and detector) and any files |
| `Styles` | Tailwind source; `npm run css` builds `wwwroot/app.css` |

## Decisions

- **The scenario folder is the workspace**: paths are checked to stay inside it, and nothing is deleted, only moved to
  `scenarios/.trash`. `import` works through `sys.path`, `#load` through a Roslyn source resolver.
- **Broker inside the application**: a real MQTT round trip with nothing to install.
- **One contract for three languages**: they run through `CodeSharp.ILanguage`. PySharp and C# see the objects `sim` and
  `detect`; MatSharp, which has no .NET objects, sees the same members as `sim_…` and `detect_…` functions. A test checks that
  the three simulators produce the same data.
- **The chart is a library component** (`PlotSharp.Blazor`), not application JavaScript.
- **Causal scores**: a score at time t uses only samples up to t, so detection can be repeated on the growing series and an
  alarm keeps its start. The same alarm seen again (same signal and message, overlapping time) is updated, not duplicated.
- **Detection statistics live in MàthemaSharp**, not in the application.
- **One laboratory per process**, shared by all browsers.

## KPIs

- Availability: share of samples with `line/running` = 1. Performance: pieces × ideal cycle / running time, capped at 1.
  Quality: 1 − scrap / pieces. OEE is their product.
- Recall and precision: overlap between alarms and injected anomalies, per signal, with the scenario tolerance.
