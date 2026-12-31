// 60 A are normal at noon and an anomaly at 3 a.m.: the current is compared with the same time of the previous days.
const int SamplesPerDay = 720;

var current = detect.values("load/current");
var score = OutlierScores.SeasonalScore<double>(current, SamplesPerDay, 3, 1.5);
detect.score("load/current", score, 6, 3);
foreach (var e in OutlierEvents.Hysteresis<double>(score, 6, 3, 2, 3))
{
    var longEvent = e.End - e.Start > 30;
    detect.alarm("load/current", e, longEvent ? "warning" : "serious",
        longEvent ? "Unusual consumption for this hour" : "Current peak");
}

var voltage = detect.values("load/voltage");
score = OutlierScores.RobustZScore<double>(voltage, 120, 30, 1, 6);
detect.score("load/voltage", score, 7, 3.5);
foreach (var e in OutlierEvents.Hysteresis<double>(score, 7, 3.5, 1, 3))
    detect.alarm("load/voltage", e, "critical", "Voltage sag");
