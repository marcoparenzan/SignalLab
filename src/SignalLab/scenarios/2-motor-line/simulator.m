% A production line driven by one motor. One 8 hour shift.
temperature = 58;
pieces = 0;
scrap = 0;
jam_start = 8 + 20 / 60 - 40 / 3600;

while sim_running
  jam_stop = sim_during(8 + 20 / 60, 360);   % unplanned stop
  break_stop = sim_during(10, 900);          % planned break: no anomaly
  repair_stop = sim_during(12.5, 900);       % bearing replaced
  running = ~(jam_stop || break_stop || repair_stop);

  if running
    current = 12 + sim_noise(0.25);
    vibration = 2.0 + sim_noise(0.12);
    target = 60;
  else
    current = 0;
    vibration = 0.1;
    target = 40;
  end

  % --- injected anomalies ---
  if sim_at(jam_start)
    sim_truth('motor/current', 'jam', 40);
  end
  if sim_during(jam_start, 40)
    current = current + 7;
  end

  if sim_at(11)
    sim_truth('motor/vibration', 'bearing wear', 5400);
  end
  if sim_during(11, 5400)
    vibration = vibration + 1.1 * (sim_hour - 11) / 1.5;   % slow drift
  end

  if sim_at(13.2)
    sim_truth('motor/temperature', 'overheating', 900);
  end
  if sim_during(13.2, 900)
    target = 92;
  end

  temperature = temperature + (target - temperature) * sim_dt / 600;

  if running
    pieces = pieces + sim_dt / 4.8;
    if sim_uniform < 0.012 * (1 + 3 * (vibration > 2.6))
      scrap = scrap + 1;
    end
  end

  sim_publish('motor/current', current);
  sim_publish('motor/vibration', vibration);
  sim_publish('motor/temperature', temperature + sim_noise(0.3));
  sim_publish('line/running', double(running));
  sim_publish('line/pieces', floor(pieces));
  sim_publish('line/scrap', scrap);
  sim_step;
end
