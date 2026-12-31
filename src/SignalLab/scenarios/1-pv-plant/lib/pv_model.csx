// The physical model of the plant, shared by the simulator and the detector.
const double Gain = 0.04;          // DC ampere per W/m2
const double Efficiency = 0.97;    // of the inverter

double DcCurrent(double irradiance) => Gain * irradiance;

double AcPower(double voltage, double current, double efficiency = Efficiency) => efficiency * voltage * current / 1000;
