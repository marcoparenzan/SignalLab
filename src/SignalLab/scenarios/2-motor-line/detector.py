# Three different anomalies need three different scores.
import clr
clr.AddReference("MathemaSharp.TimeSeries")
from MathemaSharp.TimeSeries.Interop import Outliers

running = detect.values("line/running")
current = detect.values("motor/current")
vibration = detect.values("motor/vibration")
temperature = detect.values("motor/temperature")
n = len(current)

# 1. Sudden peaks: robust z-score. A stopped motor is not an outlier, so it is replaced by the nominal value.
load = [current[i] if running[i] > 0.5 else 12.0 for i in range(n)]
score = Outliers.RobustZScore(load, 120, 30, 0.2, 6.0)
detect.score("motor/current", score, 7.0, 3.5)
for e in Outliers.Hysteresis(score, 7.0, 3.5, 2, 3):
    detect.alarm("motor/current", e, "serious", "Current peak: possible jam")

# 2. Slow drift: CUSUM accumulates small deviations that no single sample shows.
level = [vibration[i] if running[i] > 0.5 else 2.0 for i in range(n)]
score = Outliers.Cusum(level, 2.0, 0.12, 1.5, 60.0)
detect.score("motor/vibration", score, 25.0, 5.0)
for e in Outliers.Hysteresis(score, 25.0, 5.0, 3, 6):
    detect.alarm("motor/vibration", e, "warning", "Vibration drifting: check the bearing")

# 3. A physical limit, with hysteresis: alarm above 75 C, clear below 70 C.
excess = [max(0.0, t - 60.0) / 3.0 for t in temperature]
detect.score("motor/temperature", excess, 5.0, 3.33)
for e in Outliers.Hysteresis(excess, 5.0, 3.33, 3, 6):
    detect.alarm("motor/temperature", e, "critical", "Motor overheating")
