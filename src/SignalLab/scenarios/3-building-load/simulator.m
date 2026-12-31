% Absorption of a small building over four days, one sample every two minutes.
% smooth_step is a function of this file: a smooth switch-on between two hours.
while sim_running
  h = sim_hour;
  current = 14 + 46 * smooth_step(h, 8, 18) + 12 * smooth_step(h, 19, 22) + sim_noise(1.2);
  voltage = 230 + sim_noise(0.8);

  % --- injected anomalies ---
  if sim_at(10.5, 2)
    sim_truth('load/current', 'inrush peak', 240);
  end
  if sim_during(10.5, 240, 2)
    current = current + 38;
  end

  if sim_at(2, 3)
    sim_truth('load/current', 'load left on at night', 7200);
  end
  if sim_during(2, 7200, 3)
    current = current + 18;
  end

  if sim_at(15, 3)
    sim_truth('load/voltage', 'voltage sag', 360);
  end
  if sim_during(15, 360, 3)
    voltage = voltage - 28;
  end

  if sim_at(20, 4)
    sim_truth('load/current', 'inrush peak', 240);
  end
  if sim_during(20, 240, 4)
    current = current + 32;
  end

  sim_publish('load/current', current);
  sim_publish('load/voltage', voltage);
  sim_publish('load/power', voltage * current * 0.95 / 1000);
  sim_step;
end

function level = smooth_step(hour, from, to)
  level = 0.5 * (tanh((hour - from) * 3) - tanh((hour - to) * 3));
end
