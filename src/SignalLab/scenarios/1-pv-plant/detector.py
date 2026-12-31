# A cloud moves the current a lot and is normal: looking at the raw current would raise false alarms.
# What is scored is the residual from the physical model, current - gain * irradiance.
import clr
clr.AddReference("MathemaSharp.TimeSeries")
from MathemaSharp.TimeSeries.Interop import Outliers
from lib.pv_model import ac_power, dc_current

irradiance = detect.values("pv/irradiance")
current = detect.values("pv/dc_current")
voltage = detect.values("pv/dc_voltage")
power = detect.values("pv/ac_power")
n = len(current)

residual = [current[i] - dc_current(irradiance[i]) for i in range(n)]
score = Outliers.RobustZScore(residual, 120, 30, 0.2, 6.0)
detect.score("pv/dc_current", score, 7.0, 3.5)
for e in Outliers.Hysteresis(score, 7.0, 3.5, 1, 4):
    if e.PeakScore > 0:
        detect.alarm("pv/dc_current", e, "serious", "Current spike: check connectors")
    else:
        detect.alarm("pv/dc_current", e, "critical", "Current below the model: string fault")

balance = [power[i] - ac_power(voltage[i], current[i]) for i in range(n)]
score = Outliers.RobustZScore(balance, 120, 30, 0.2, 6.0)
detect.score("pv/ac_power", score, 7.0, 3.5)
for e in Outliers.Hysteresis(score, 7.0, 3.5, 1, 3):
    detect.alarm("pv/ac_power", e, "critical", "Inverter not converting")
