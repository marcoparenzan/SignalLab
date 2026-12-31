// A production line driven by one motor. One 8 hour shift.
var temperature = 58.0;
var pieces = 0.0;
var scrap = 0;

while (sim.running)
{
    var jamStop = sim.during(8 + 20.0 / 60, 360);      // unplanned stop
    var breakStop = sim.during(10, 900);               // planned break: no anomaly
    var repairStop = sim.during(12.5, 900);            // bearing replaced
    var running = !(jamStop || breakStop || repairStop);

    var current = running ? 12 + sim.noise(0.25) : 0;
    var vibration = running ? 2.0 + sim.noise(0.12) : 0.1;
    var target = running ? 60.0 : 40.0;

    // --- injected anomalies ---
    var jamStart = 8 + 20.0 / 60 - 40.0 / 3600;
    if (sim.at(jamStart)) sim.truth("motor/current", "jam", 40);
    if (sim.during(jamStart, 40)) current += 7;

    if (sim.at(11)) sim.truth("motor/vibration", "bearing wear", 5400);
    if (sim.during(11, 5400)) vibration += 1.1 * (sim.hour - 11) / 1.5;   // slow drift, below any spike threshold

    if (sim.at(13.2)) sim.truth("motor/temperature", "overheating", 900);
    if (sim.during(13.2, 900)) target = 92;

    temperature += (target - temperature) * sim.dt / 600;

    if (running)
    {
        pieces += sim.dt / 4.8;
        if (sim.uniform() < 0.012 * (vibration > 2.6 ? 4 : 1)) scrap++;
    }

    sim.publish("motor/current", current);
    sim.publish("motor/vibration", vibration);
    sim.publish("motor/temperature", temperature + sim.noise(0.3));
    sim.publish("line/running", running ? 1 : 0);
    sim.publish("line/pieces", Math.Floor(pieces));
    sim.publish("line/scrap", scrap);
    sim.step();
}
