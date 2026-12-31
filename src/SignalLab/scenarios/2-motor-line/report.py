# Not a detector: a script to run on the data already received ("Detect" on this file). It only prints.
for signal in detect.signals:
    values = detect.values(signal)
    print(f"{signal:20} min {min(values):8.2f}  mean {sum(values) / len(values):8.2f}  max {max(values):8.2f}")
