% Photovoltaic plant: 4 strings, one inverter. dc_current and ac_power are in lib/.
cloud = 1.0;

while sim_running
  sun = max(0, sin(pi * (sim_hour - 6) / 14));
  if sim_uniform < 0.01                      % a cloud arrives...
    cloud = 0.45 + 0.5 * sim_uniform;
  end
  cloud = cloud + (1.0 - cloud) * 0.04;      % ...and leaves
  irradiance = 1000 * sun ^ 1.3 * cloud;

  current = dc_current(irradiance);
  voltage = 0;
  if irradiance > 5
    voltage = 600 - 40 * sun + sim_noise(2);
  end

  % --- injected anomalies ---
  if sim_at(9.7)
    sim_truth('pv/dc_current', 'arcing connector', 90);
  end
  if sim_during(9.7, 90)
    current = current + 9;
  end

  if sim_at(11.5)
    sim_truth('pv/dc_current', 'string lost', 2400);
  end
  if sim_during(11.5, 2400)
    current = current * 0.75;
  end

  inverter = 0.97;
  if sim_at(14.2)
    sim_truth('pv/ac_power', 'inverter trip', 720);
  end
  if sim_during(14.2, 720)
    inverter = 0;
  end

  if irradiance > 5
    current = max(0, current + sim_noise(0.15));
    power = max(0, ac_power(voltage, current, inverter) + sim_noise(0.08));
  else
    current = 0;
    power = max(0, ac_power(voltage, current, inverter));
  end

  sim_publish('pv/irradiance', irradiance);
  sim_publish('pv/dc_current', current);
  sim_publish('pv/dc_voltage', voltage);
  sim_publish('pv/ac_power', power);
  sim_step;
end
