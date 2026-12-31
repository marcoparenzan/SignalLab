% 60 A are normal at noon and an anomaly at 3 a.m.: compare with the same time of the previous days.
samples_per_day = 720;

current = detect_values('load/current');
score = outlier_seasonal(current, samples_per_day, 3, 1.5);
detect_score('load/current', score, 6, 3);
events = outlier_hysteresis(score, 6, 3, 2, 3);
for k = 1:size(events, 1)
  if events(k, 2) - events(k, 1) > 30
    detect_alarm('load/current', events(k, :), 'warning', 'Unusual consumption for this hour');
  else
    detect_alarm('load/current', events(k, :), 'serious', 'Current peak');
  end
end

voltage = detect_values('load/voltage');
score = outlier_robust(voltage, 120, 30, 1, 6);
detect_score('load/voltage', score, 7, 3.5);
events = outlier_hysteresis(score, 7, 3.5, 1, 3);
for k = 1:size(events, 1)
  detect_alarm('load/voltage', events(k, :), 'critical', 'Voltage sag');
end
