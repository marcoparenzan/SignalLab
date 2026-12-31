#load "lib/pv_model.csx"
// A cloud moves the current a lot and is normal: looking at the raw current would raise false alarms.
// What is scored is the residual from the physical model, current - gain * irradiance.
var irradiance = detect.values("pv/irradiance");
var current = detect.values("pv/dc_current");
var voltage = detect.values("pv/dc_voltage");
var power = detect.values("pv/ac_power");

var residual = current.Select((c, i) => c - DcCurrent(irradiance[i])).ToArray();
var score = OutlierScores.RobustZScore<double>(residual, 120, 30, 0.2, 6);
detect.score("pv/dc_current", score, 7, 3.5);
foreach (var e in OutlierEvents.Hysteresis<double>(score, 7, 3.5, 1, 4))
    if (e.PeakScore > 0) detect.alarm("pv/dc_current", e, "serious", "Current spike: check connectors");
    else detect.alarm("pv/dc_current", e, "critical", "Current below the model: string fault");

var balance = power.Select((p, i) => p - AcPower(voltage[i], current[i])).ToArray();
score = OutlierScores.RobustZScore<double>(balance, 120, 30, 0.2, 6);
detect.score("pv/ac_power", score, 7, 3.5);
foreach (var e in OutlierEvents.Hysteresis<double>(score, 7, 3.5, 1, 3))
    detect.alarm("pv/ac_power", e, "critical", "Inverter not converting");
