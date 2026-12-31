# The physical model of the plant, shared by the simulator and the detector.
GAIN = 0.04          # DC ampere per W/m2
EFFICIENCY = 0.97    # of the inverter


def dc_current(irradiance):
    return GAIN * irradiance


def ac_power(voltage, current, efficiency=EFFICIENCY):
    return efficiency * voltage * current / 1000
