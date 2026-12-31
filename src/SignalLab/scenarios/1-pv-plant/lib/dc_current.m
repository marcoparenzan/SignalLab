% The physical model of the plant, shared by the simulator and the detector.
function current = dc_current(irradiance)
  current = 0.04 * irradiance;               % DC ampere per W/m2
end
