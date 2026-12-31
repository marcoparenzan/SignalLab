using CodeSharp;
using MathemaSharp.TimeSeries;
using MatSharpLib;
using MatSharpLib.Lexing;
using MatSharpLib.Parsing;
using MatSharpLib.Runtime;

namespace SignalLab.Scripting;

/// <summary>
/// MatSharp (MATLAB/Octave) behind the CodeSharp contract. MATLAB has no .NET objects, so <c>sim</c> and <c>detect</c>
/// become functions: <c>sim_publish</c>, <c>sim_step</c>, <c>detect_values</c>, <c>detect_alarm</c>, <c>outlier_robust</c>, …
/// Functions in <c>.m</c> files of the scenario folder and its subfolders are found by name.
/// </summary>
public sealed class MatSharpScriptLanguage : ILanguage
{
    public string Id => "matsharp";
    public string DisplayName => "MatSharp";
    public string Version => typeof(MatEngine).Assembly.GetName().Version?.ToString() ?? "0";
    public IReadOnlyList<string> FileExtensions { get; } = [".m"];
    public LanguageCapabilities Capabilities => LanguageCapabilities.Check;
    public ILanguageSession CreateSession(SessionOptions? options = null) => new Session(this, options ?? new());

    private sealed class Session : ILanguageSession
    {
        private readonly MatEngine engine;
        private readonly Dictionary<string, object?> variables = [];

        public Session(MatSharpScriptLanguage language, SessionOptions options)
        {
            Language = language;
            engine = new MatEngine(options.Output ?? Console.Out, options.Error ?? options.Output ?? Console.Error);
            RegisterOutliers();
            foreach (var (name, value) in options.Variables ?? new Dictionary<string, object?>()) SetVariable(name, value);
        }

        public ILanguage Language { get; }
        public IReadOnlyDictionary<string, object?> Variables => variables;
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;

        public void SetVariable(string name, object? value)
        {
            if (value is SimulationHost sim) Register(sim);
            else if (value is DetectorHost detect) Register(detect);
            else throw new ArgumentException($"A MatSharp script has only the hosts 'sim' and 'detect', not '{name}'.", nameof(name));
            variables[name] = value;
        }

        public ValueTask<IReadOnlyList<Diagnostic>> CheckAsync(SourceText source, CancellationToken cancellationToken = default)
        {
            try { Parser.Parse(source.Text, source.FileName); return ValueTask.FromResult<IReadOnlyList<Diagnostic>>([]); }
            catch (Exception e) when (e is MatSyntaxError or MatException) { return ValueTask.FromResult<IReadOnlyList<Diagnostic>>([Map(e, source.FileName)]); }
        }

        public async ValueTask<ExecutionResult> RunAsync(SourceText source, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (Path.IsPathFullyQualified(source.FileName) && Path.GetDirectoryName(source.FileName) is { } folder && Directory.Exists(folder))
            {
                engine.Interp.SearchPaths.Add(folder);
                engine.Interp.SearchPaths.AddRange(Directory.EnumerateDirectories(folder, "*", SearchOption.AllDirectories));
            }
            try { await Task.Run(() => engine.Run(source.Text, source.FileName), CancellationToken.None); return ExecutionResult.Ok(); }
            catch (Exception e) { return ExecutionResult.Failed(Map(e, source.FileName)); }
        }

        public ValueTask<ExecutionResult> EvaluateAsync(SourceText expression, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        private static Diagnostic Map(Exception e, string file) => e switch
        {
            MatSyntaxError s => new Diagnostic("MAT-SYNTAX", s.Message, DiagnosticSeverity.Error, new SourceSpan(file, s.Line, 1)),
            MatException m => new Diagnostic(string.IsNullOrEmpty(m.Identifier) ? "MAT-ERROR" : m.Identifier, m.Message),
            _ => new Diagnostic("MAT-HOST", e.Message),
        };

        // ------------------------------------------------------------- argument and result conversion
        private static double Number(MValue[] a, int i, double? otherwise = null)
            => i < a.Length && a[i] is Mat { Re.Length: > 0 } m ? m.Re[0]
                : otherwise ?? throw new MatException("SignalLab:arguments", $"Argument {i + 1} must be a number.");

        private static string Text(MValue[] a, int i)
            => i < a.Length && a[i] is Mat m ? m.AsString() : throw new MatException("SignalLab:arguments", $"Argument {i + 1} must be text.");

        private static double[] Vector(MValue[] a, int i)
            => i < a.Length && a[i] is Mat m ? m.Re : throw new MatException("SignalLab:arguments", $"Argument {i + 1} must be a vector.");

        private void Value(string name, Func<MValue[], MValue> f) => engine.Interp.Builtins[name] = (_, a, _) => [f(a)];

        private void Action(string name, Action<MValue[]> f) => engine.Interp.Builtins[name] = (_, a, _) => { f(a); return []; };

        private void Register(SimulationHost sim)
        {
            Value("sim_running", _ => Mat.Bool(sim.running));
            Value("sim_time", _ => Mat.Scalar(sim.time));
            Value("sim_hour", _ => Mat.Scalar(sim.hour));
            Value("sim_day", _ => Mat.Scalar(sim.day));
            Value("sim_dt", _ => Mat.Scalar(sim.dt));
            Value("sim_noise", a => Mat.Scalar(sim.noise(Number(a, 0))));
            Value("sim_uniform", _ => Mat.Scalar(sim.uniform()));
            Value("sim_at", a => Mat.Bool(sim.at(Number(a, 0), (int)Number(a, 1, 1))));
            Value("sim_during", a => Mat.Bool(sim.during(Number(a, 0), Number(a, 1), (int)Number(a, 2, 1))));
            Action("sim_step", _ => sim.step());
            Action("sim_publish", a => sim.publish(Text(a, 0), Number(a, 1)));
            Action("sim_truth", a => sim.truth(Text(a, 0), Text(a, 1), Number(a, 2)));
        }

        private void Register(DetectorHost detect)
        {
            Value("detect_signals", _ => MCell.Row(detect.signals.Select(s => (MValue)Mat.Str(s))));
            Value("detect_has", a => Mat.Bool(detect.has(Text(a, 0))));
            Value("detect_values", a => Mat.Row([.. detect.values(Text(a, 0))]));
            Value("detect_times", a => Mat.Row([.. detect.times(Text(a, 0))]));
            Action("detect_score", a => detect.score(Text(a, 0), [.. Vector(a, 1)], Number(a, 2), Number(a, 3)));
            // detect_alarm(signal, events(k,:), severity, message); the row is [start end peak peakScore active], 1-based.
            Action("detect_alarm", a =>
            {
                var row = Vector(a, 1);
                if (row.Length < 5) throw new MatException("SignalLab:arguments", "detect_alarm needs a row of outlier_hysteresis.");
                var e = new OutlierEvent<double>((int)row[0] - 1, (int)row[1] - 1, (int)row[2] - 1, row[3], row[4] != 0);
                detect.alarm(Text(a, 0), e, Text(a, 2), Text(a, 3));
            });
        }

        private void RegisterOutliers()
        {
            Value("outlier_rolling", a => Mat.Row(OutlierScores.RollingZScore<double>(
                Vector(a, 0), (int)Number(a, 1), (int)Number(a, 2, 10), Number(a, 3, 1e-9))));
            Value("outlier_robust", a => Mat.Row(OutlierScores.RobustZScore<double>(
                Vector(a, 0), (int)Number(a, 1), (int)Number(a, 2, 10), Number(a, 3, 1e-9), Number(a, 4, 0))));
            Value("outlier_seasonal", a => Mat.Row(OutlierScores.SeasonalScore<double>(
                Vector(a, 0), (int)Number(a, 1), (int)Number(a, 2, 3), Number(a, 3, 1e-9))));
            Value("outlier_cusum", a => Mat.Row(OutlierScores.Cusum<double>(
                Vector(a, 0), Number(a, 1), Number(a, 2), Number(a, 3, 0.5), Number(a, 4, 0))));
            Value("outlier_hysteresis", a =>
            {
                var events = OutlierEvents.Hysteresis<double>(Vector(a, 0), Number(a, 1), Number(a, 2), (int)Number(a, 3, 1), (int)Number(a, 4, 1));
                var n = events.Count;
                var data = new double[n * 5]; // column-major
                for (var i = 0; i < n; i++)
                {
                    var e = events[i];
                    double[] row = [e.Start + 1, e.End + 1, e.Peak + 1, e.PeakScore, e.Active ? 1 : 0];
                    for (var c = 0; c < 5; c++) data[c * n + i] = row[c];
                }
                return Mat.Matrix(n, 5, data);
            });
        }
    }
}
