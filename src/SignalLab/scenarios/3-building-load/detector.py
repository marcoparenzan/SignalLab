# 60 A are normal at noon and an anomaly at 3 a.m.: the current is compared with the same time of the previous days.
import clr
clr.AddReference("MathemaSharp.TimeSeries")
from MathemaSharp.TimeSeries.Interop import Outliers

SAMPLES_PER_DAY = 720

current = detect.values("load/current")
score = Outliers.SeasonalScore(current, SAMPLES_PER_DAY, 3, 1.5)
detect.score("load/current", score, 6.0, 3.0)
for e in Outliers.Hysteresis(score, 6.0, 3.0, 2, 3):
    long_event = e.End - e.Start > 30
    detect.alarm("load/current", e, "warning" if long_event else "serious",
                 "Unusual consumption for this hour" if long_event else "Current peak")

voltage = detect.values("load/voltage")
score = Outliers.RobustZScore(voltage, 120, 30, 1.0, 6.0)
detect.score("load/voltage", score, 7.0, 3.5)
for e in Outliers.Hysteresis(score, 7.0, 3.5, 1, 3):
    detect.alarm("load/voltage", e, "critical", "Voltage sag")
