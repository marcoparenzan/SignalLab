function power = ac_power(voltage, current, efficiency)
  if nargin < 3
    efficiency = 0.97;                       % of the inverter
  end
  power = efficiency .* voltage .* current / 1000;
end
