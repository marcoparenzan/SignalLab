% What is scored is the residual from the physical model: a cloud is normal, a lost string is not.
irradiance = detect_values('pv/irradiance');
current = detect_values('pv/dc_current');
voltage = detect_values('pv/dc_voltage');
power = detect_values('pv/ac_power');

score = outlier_robust(current - dc_current(irradiance), 120, 30, 0.2, 6);
detect_score('pv/dc_current', score, 7, 3.5);
events = outlier_hysteresis(score, 7, 3.5, 1, 4);
for k = 1:size(events, 1)
  if events(k, 4) > 0
    detect_alarm('pv/dc_current', events(k, :), 'serious', 'Current spike: check connectors');
  else
    detect_alarm('pv/dc_current', events(k, :), 'critical', 'Current below the model: string fault');
  end
end

score = outlier_robust(power - ac_power(voltage, current), 120, 30, 0.2, 6);
detect_score('pv/ac_power', score, 7, 3.5);
events = outlier_hysteresis(score, 7, 3.5, 1, 3);
for k = 1:size(events, 1)
  detect_alarm('pv/ac_power', events(k, :), 'critical', 'Inverter not converting');
end
