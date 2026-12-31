% Three different anomalies need three different scores.
running = detect_values('line/running');
current = detect_values('motor/current');
vibration = detect_values('motor/vibration');
temperature = detect_values('motor/temperature');

% 1. Sudden peaks. A stopped motor is not an outlier: it takes the nominal value.
load_current = current;
load_current(running <= 0.5) = 12;
score = outlier_robust(load_current, 120, 30, 0.2, 6);
detect_score('motor/current', score, 7, 3.5);
events = outlier_hysteresis(score, 7, 3.5, 2, 3);
for k = 1:size(events, 1)
  detect_alarm('motor/current', events(k, :), 'serious', 'Current peak: possible jam');
end

% 2. Slow drift: CUSUM.
level = vibration;
level(running <= 0.5) = 2;
score = outlier_cusum(level, 2, 0.12, 1.5, 60);
detect_score('motor/vibration', score, 25, 5);
events = outlier_hysteresis(score, 25, 5, 3, 6);
for k = 1:size(events, 1)
  detect_alarm('motor/vibration', events(k, :), 'warning', 'Vibration drifting: check the bearing');
end

% 3. A physical limit, with hysteresis: alarm above 75 C, clear below 70 C.
excess = max(0, temperature - 60) / 3;
detect_score('motor/temperature', excess, 5, 3.33);
events = outlier_hysteresis(excess, 5, 3.33, 3, 6);
for k = 1:size(events, 1)
  detect_alarm('motor/temperature', events(k, :), 'critical', 'Motor overheating');
end
