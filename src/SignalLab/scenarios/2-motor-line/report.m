% Not a detector: run it on the data already received ("Detect with this"). It only prints.
signals = detect_signals;
for k = 1:numel(signals)
  values = detect_values(signals{k});
  fprintf('%-20s min %8.2f  mean %8.2f  max %8.2f\n', signals{k}, min(values), mean(values), max(values));
end
