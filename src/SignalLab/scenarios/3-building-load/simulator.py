# Absorption of a small building over four days, one sample every two minutes.
import math

def bump(hour, start, end):
    """Smooth switch-on between two hours."""
    return 0.5 * (math.tanh((hour - start) * 3) - math.tanh((hour - end) * 3))

while sim.running:
    h = sim.hour
    current = 14 + 46 * bump(h, 8, 18) + 12 * bump(h, 19, 22) + sim.noise(1.2)
    voltage = 230 + sim.noise(0.8)

    # --- injected anomalies ---
    if sim.at(10.5, 2):
        sim.truth("load/current", "inrush peak", 240)
    if sim.during(10.5, 240, 2):
        current += 38

    if sim.at(2.0, 3):
        sim.truth("load/current", "load left on at night", 7200)
    if sim.during(2.0, 7200, 3):
        current += 18

    if sim.at(15.0, 3):
        sim.truth("load/voltage", "voltage sag", 360)
    if sim.during(15.0, 360, 3):
        voltage -= 28

    if sim.at(20.0, 4):
        sim.truth("load/current", "inrush peak", 240)
    if sim.during(20.0, 240, 4):
        current += 32

    sim.publish("load/current", current)
    sim.publish("load/voltage", voltage)
    sim.publish("load/power", voltage * current * 0.95 / 1000)
    sim.step()
