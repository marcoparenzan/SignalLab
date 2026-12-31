// Three different anomalies need three different scores.
var running = detect.values("line/running");
var current = detect.values("motor/current");
var vibration = detect.values("motor/vibration");
var temperature = detect.values("motor/temperature");

// 1. Sudden peaks: robust z-score. A stopped motor is not an outlier, so it is replaced by the nominal value.
var load = current.Select((c, i) => running[i] > 0.5 ? c : 12).ToArray();
var score = OutlierScores.RobustZScore<double>(load, 120, 30, 0.2, 6);
detect.score("motor/current", score, 7, 3.5);
foreach (var e in OutlierEvents.Hysteresis<double>(score, 7, 3.5, 2, 3))
    detect.alarm("motor/current", e, "serious", "Current peak: possible jam");

// 2. Slow drift: CUSUM accumulates small deviations that no single sample shows.
var level = vibration.Select((v, i) => running[i] > 0.5 ? v : 2).ToArray();
score = OutlierScores.Cusum<double>(level, 2, 0.12, 1.5, 60);
detect.score("motor/vibration", score, 25, 5);
foreach (var e in OutlierEvents.Hysteresis<double>(score, 25, 5, 3, 6))
    detect.alarm("motor/vibration", e, "warning", "Vibration drifting: check the bearing");

// 3. A physical limit, with hysteresis: alarm above 75 C, clear below 70 C.
var excess = temperature.Select(t => Math.Max(0, t - 60) / 3).ToArray();
detect.score("motor/temperature", excess, 5, 3.33);
foreach (var e in OutlierEvents.Hysteresis<double>(excess, 5, 3.33, 3, 6))
    detect.alarm("motor/temperature", e, "critical", "Motor overheating");
