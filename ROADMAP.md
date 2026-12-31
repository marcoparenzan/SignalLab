# Roadmap

- Streaming detection (`HysteresisTrigger` fed sample by sample) in place of re-running on the whole queue.
- Persist series and alarms; replay of recorded data and CSV import.
- Acknowledge alarms and notify outside the page (MQTT topic, webhook).
- Forecast-based detection with the existing ARIMA, Kalman and STL.
- Completion of `sim` and `detect` in the editor.
- Connection to the Industrial Sim project and to FlowSharp.
