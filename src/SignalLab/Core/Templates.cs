namespace SignalLab.Core;

/// <summary>Starting scripts of a new scenario.</summary>
internal static class Templates
{
    public static readonly (string Path, string Text)[] All =
    [
        ("simulator.py", """
            import math

            while sim.running:
                value = 10 + 2 * math.sin(sim.time / 600) + sim.noise(0.2)

                if sim.at(1.0):
                    sim.truth("demo/value", "spike", 60)
                if sim.during(1.0, 60):
                    value += 8

                sim.publish("demo/value", value)
                sim.step()
            """),
        ("simulator.csx", """
            while (sim.running)
            {
                var value = 10 + 2 * Math.Sin(sim.time / 600) + sim.noise(0.2);

                if (sim.at(1.0)) sim.truth("demo/value", "spike", 60);
                if (sim.during(1.0, 60)) value += 8;

                sim.publish("demo/value", value);
                sim.step();
            }
            """),
        ("detector.py", """
            import clr
            clr.AddReference("MathemaSharp.TimeSeries")
            from MathemaSharp.TimeSeries.Interop import Outliers

            values = detect.values("demo/value")
            score = Outliers.RobustZScore(values, 60, 20, 0.2, 6.0)
            detect.score("demo/value", score, 6.0, 3.0)
            for e in Outliers.Hysteresis(score, 6.0, 3.0, 2, 3):
                detect.alarm("demo/value", e, "warning", "Value out of range")
            """),
        ("detector.csx", """
            var values = detect.values("demo/value");
            var score = OutlierScores.RobustZScore<double>(values, 60, 20, 0.2, 6);
            detect.score("demo/value", score, 6, 3);
            foreach (var e in OutlierEvents.Hysteresis<double>(score, 6, 3, 2, 3))
                detect.alarm("demo/value", e, "warning", "Value out of range");
            """),
        ("simulator.m", """
            while sim_running
              value = 10 + 2 * sin(sim_time / 600) + sim_noise(0.2);

              if sim_at(1.0)
                sim_truth('demo/value', 'spike', 60);
              end
              if sim_during(1.0, 60)
                value = value + 8;
              end

              sim_publish('demo/value', value);
              sim_step;
            end
            """),
        ("detector.m", """
            values = detect_values('demo/value');
            score = outlier_robust(values, 60, 20, 0.2, 6);
            detect_score('demo/value', score, 6, 3);
            events = outlier_hysteresis(score, 6, 3, 2, 3);
            for k = 1:size(events, 1)
              detect_alarm('demo/value', events(k, :), 'warning', 'Value out of range');
            end
            """),
    ];
}
