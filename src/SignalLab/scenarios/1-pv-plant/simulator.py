# Photovoltaic plant: 4 strings, one inverter.
import math

from lib.pv_model import EFFICIENCY, ac_power, dc_current

cloud = 1.0

while sim.running:
    sun = max(0.0, math.sin(math.pi * (sim.hour - 6) / 14))
    if sim.uniform() < 0.01:                     # a cloud arrives...
        cloud = 0.45 + 0.5 * sim.uniform()
    cloud += (1.0 - cloud) * 0.04                # ...and leaves
    irradiance = 1000 * sun ** 1.3 * cloud

    current = dc_current(irradiance)
    voltage = 600 - 40 * sun + sim.noise(2.0) if irradiance > 5 else 0.0

    # --- injected anomalies ---
    if sim.at(9.7):
        sim.truth("pv/dc_current", "arcing connector", 90)
    if sim.during(9.7, 90):
        current += 9

    if sim.at(11.5):
        sim.truth("pv/dc_current", "string lost", 2400)
    if sim.during(11.5, 2400):
        current *= 0.75

    inverter = EFFICIENCY
    if sim.at(14.2):
        sim.truth("pv/ac_power", "inverter trip", 720)
    if sim.during(14.2, 720):
        inverter = 0.0

    current = max(0.0, current + sim.noise(0.15)) if irradiance > 5 else 0.0
    power = max(0.0, ac_power(voltage, current, inverter) + (sim.noise(0.08) if irradiance > 5 else 0.0))

    sim.publish("pv/irradiance", irradiance)
    sim.publish("pv/dc_current", current)
    sim.publish("pv/dc_voltage", voltage)
    sim.publish("pv/ac_power", power)
    sim.step()
