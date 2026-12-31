// Not a detector: a script to run on the data already received ("Detect" on this file). It only prints.
foreach (var signal in detect.signals)
{
    var values = detect.values(signal);
    print($"{signal,-20} min {values.Min(),8:F2}  mean {values.Average(),8:F2}  max {values.Max(),8:F2}");
}
