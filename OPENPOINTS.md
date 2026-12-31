# Open points

- The MatSharp adapter with the host functions lives in SignalLab: `MatSharp.CodeSharp` has no way to register them.
- Thresholds and windows are tuned by hand on these simulated data. 100% recall says nothing about real plants.
- Building scenario: the peak of day 2 also raises an alarm on day 3 at the same hour (precision 80%), because with two previous
  days the median is their mean.
- A script that loops without calling `sim.step()` or publishing cannot be stopped; restart the application.
- Detection re-reads the whole queue (20 000 samples per signal) every second; not measured with many signals.
- Series and alarms are in memory only.
- External MQTT publishers are not tested.
- The UI was checked in headless Edge at desktop width; not on phones or other browsers.
- PySharp does not import from a folder without `__init__.py` (CPython does).
- The editor does not notice that an open, modified file changed on disk; saving overwrites it.
