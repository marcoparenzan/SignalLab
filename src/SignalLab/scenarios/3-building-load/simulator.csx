// Absorption of a small building over four days, one sample every two minutes.
double Bump(double hour, double start, double end)   // smooth switch-on between two hours
    => 0.5 * (Math.Tanh((hour - start) * 3) - Math.Tanh((hour - end) * 3));

while (sim.running)
{
    var h = sim.hour;
    var current = 14 + 46 * Bump(h, 8, 18) + 12 * Bump(h, 19, 22) + sim.noise(1.2);
    var voltage = 230 + sim.noise(0.8);

    // --- injected anomalies ---
    if (sim.at(10.5, 2)) sim.truth("load/current", "inrush peak", 240);
    if (sim.during(10.5, 240, 2)) current += 38;

    if (sim.at(2, 3)) sim.truth("load/current", "load left on at night", 7200);
    if (sim.during(2, 7200, 3)) current += 18;

    if (sim.at(15, 3)) sim.truth("load/voltage", "voltage sag", 360);
    if (sim.during(15, 360, 3)) voltage -= 28;

    if (sim.at(20, 4)) sim.truth("load/current", "inrush peak", 240);
    if (sim.during(20, 240, 4)) current += 32;

    sim.publish("load/current", current);
    sim.publish("load/voltage", voltage);
    sim.publish("load/power", voltage * current * 0.95 / 1000);
    sim.step();
}
