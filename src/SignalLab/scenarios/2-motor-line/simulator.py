# A production line driven by one motor. One 8 hour shift.
temperature = 58.0
pieces = 0.0
scrap = 0

while sim.running:
    jam_stop = sim.during(8 + 20 / 60, 360)          # unplanned stop
    break_stop = sim.during(10.0, 900)               # planned break: no anomaly
    repair_stop = sim.during(12.5, 900)              # bearing replaced
    running = not (jam_stop or break_stop or repair_stop)

    current = 12 + sim.noise(0.25) if running else 0.0
    vibration = 2.0 + sim.noise(0.12) if running else 0.1
    target = 60.0 if running else 40.0

    # --- injected anomalies ---
    jam_start = 8 + 20 / 60 - 40 / 3600
    if sim.at(jam_start):
        sim.truth("motor/current", "jam", 40)
    if sim.during(jam_start, 40):
        current += 7

    if sim.at(11.0):
        sim.truth("motor/vibration", "bearing wear", 5400)
    if sim.during(11.0, 5400):
        vibration += 1.1 * (sim.hour - 11.0) / 1.5     # slow drift, below any spike threshold

    if sim.at(13.2):
        sim.truth("motor/temperature", "overheating", 900)
    if sim.during(13.2, 900):
        target = 92.0

    temperature += (target - temperature) * sim.dt / 600

    if running:
        made = sim.dt / 4.8
        pieces += made
        if sim.uniform() < 0.012 * (4 if vibration > 2.6 else 1):
            scrap += 1

    sim.publish("motor/current", current)
    sim.publish("motor/vibration", vibration)
    sim.publish("motor/temperature", temperature + sim.noise(0.3))
    sim.publish("line/running", 1 if running else 0)
    sim.publish("line/pieces", int(pieces))
    sim.publish("line/scrap", scrap)
    sim.step()
