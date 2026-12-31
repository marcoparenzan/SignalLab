#load "lib/pv_model.csx"
// Photovoltaic plant: 4 strings, one inverter.
var cloud = 1.0;

while (sim.running)
{
    var sun = Math.Max(0, Math.Sin(Math.PI * (sim.hour - 6) / 14));
    if (sim.uniform() < 0.01) cloud = 0.45 + 0.5 * sim.uniform();   // a cloud arrives...
    cloud += (1.0 - cloud) * 0.04;                                  // ...and leaves
    var irradiance = 1000 * Math.Pow(sun, 1.3) * cloud;

    var current = DcCurrent(irradiance);
    var voltage = irradiance > 5 ? 600 - 40 * sun + sim.noise(2) : 0;

    // --- injected anomalies ---
    if (sim.at(9.7)) sim.truth("pv/dc_current", "arcing connector", 90);
    if (sim.during(9.7, 90)) current += 9;

    if (sim.at(11.5)) sim.truth("pv/dc_current", "string lost", 2400);
    if (sim.during(11.5, 2400)) current *= 0.75;

    var inverter = Efficiency;
    if (sim.at(14.2)) sim.truth("pv/ac_power", "inverter trip", 720);
    if (sim.during(14.2, 720)) inverter = 0;

    current = irradiance > 5 ? Math.Max(0, current + sim.noise(0.15)) : 0;
    var power = Math.Max(0, AcPower(voltage, current, inverter) + (irradiance > 5 ? sim.noise(0.08) : 0));

    sim.publish("pv/irradiance", irradiance);
    sim.publish("pv/dc_current", current);
    sim.publish("pv/dc_voltage", voltage);
    sim.publish("pv/ac_power", power);
    sim.step();
}
