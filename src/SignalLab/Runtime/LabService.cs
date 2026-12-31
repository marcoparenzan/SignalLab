using System.Text;
using CodeSharp;
using SignalLab.Core;
using SignalLab.Messaging;
using SignalLab.Scripting;

namespace SignalLab.Runtime;

public enum RunState { Idle, Running, Finished, Stopped, Failed }

public sealed record Alarm(int Id, string Signal, string Severity, string Message, double Start, double End, double PeakTime, double PeakValue, double PeakScore, bool Active);

/// <summary>
/// The laboratory: the current scenario, the simulator run, the periodic detection, the alarms. One per application,
/// shared by all the browsers that are connected.
/// </summary>
public sealed class LabService
{
    private const int LogLines = 200;

    private readonly object gate = new();
    private readonly SemaphoreSlim detection = new(1, 1);
    private readonly MqttBus bus;
    private readonly LanguageRegistry languages;
    private readonly List<Alarm> alarms = [];
    private readonly List<string> log = [];
    private IReadOnlyList<ScoreSeries> scores = [];
    private CancellationTokenSource? cancellation;
    private SimulationHost? simulation;
    private int nextAlarm = 1;
    private double speed = 600;
    private bool detecting = true;

    public LabService(ScenarioCatalog catalog, TimeSeriesStore store, MqttBus bus, LanguageRegistry languages)
    {
        Catalog = catalog;
        Store = store;
        this.bus = bus;
        this.languages = languages;
        Scenario = catalog.All().FirstOrDefault() ?? throw new InvalidOperationException($"No scenario found in '{catalog.Root}'.");
        UseDefaultScripts();
    }

    public ScenarioCatalog Catalog { get; }
    public TimeSeriesStore Store { get; }
    public Scenario Scenario { get; private set; }
    public RunState State { get; private set; }
    /// <summary>The script that Play runs.</summary>
    public string SimulatorFile { get; set; } = "";
    /// <summary>The script that watches the data.</summary>
    public string DetectorFile { get; set; } = "";
    public string? Error { get; private set; }
    public string? DetectorError { get; private set; }
    public Task Completion { get; private set; } = Task.CompletedTask;
    public int BrokerPort => bus.Port;
    public string? LastTopic => bus.LastTopic;

    /// <summary>Simulated seconds per real second; 0 = as fast as possible.</summary>
    public double Speed
    {
        get => speed;
        set { speed = value; if (simulation is { } s) s.Speed = value; }
    }

    public double? SimulatedTime => simulation?.time;
    public double Progress => simulation?.Progress ?? 0;
    public double SecondsLeft => simulation?.SecondsLeft ?? 0;

    public IReadOnlyList<Alarm> Alarms { get { lock (gate) return [.. alarms.OrderByDescending(a => a.Start).ThenByDescending(a => a.Id)]; } }

    public IReadOnlyList<ScoreSeries> Scores { get { lock (gate) return scores; } }

    public string Log { get { lock (gate) return string.Join('\n', log); } }

    public KpiSet Kpis() => Runtime.Kpis.Compute(Scenario, Store, Alarms);

    public bool IsScript(string path) => languages.TryGetByFile(path, out _);

    /// <summary>The scripts of the current scenario.</summary>
    public IReadOnlyList<string> ScriptFiles() => [.. Catalog.Files(Scenario.Id).Where(f => !f.IsFolder && IsScript(f.Path)).Select(f => f.Path)];

    public void Select(string id)
    {
        lock (gate)
        {
            if (State == RunState.Running) throw new InvalidOperationException("Stop the simulation before changing scenario.");
            Scenario = Catalog.Load(id);
            Reset();
            UseDefaultScripts();
            State = RunState.Idle;
        }
    }

    /// <summary>Makes a script the default of the scenario for Play or for detection, and saves it in scenario.json.</summary>
    public void SetDefault(string path, bool simulator)
    {
        var id = Scenario.Id;
        var node = System.Text.Json.Nodes.JsonNode.Parse(Catalog.Read(id, ScenarioCatalog.Manifest)!,
            documentOptions: new() { CommentHandling = System.Text.Json.JsonCommentHandling.Skip, AllowTrailingCommas = true })!;
        node[simulator ? "simulator" : "detector"] = path;
        Catalog.Write(id, ScenarioCatalog.Manifest, node.ToJsonString(new() { WriteIndented = true }));
        if (simulator) SimulatorFile = path;
        else DetectorFile = path;
        ReloadScenario();
    }

    /// <summary>Picks up changes to scenario.json.</summary>
    public void ReloadScenario()
    {
        lock (gate)
            if (State != RunState.Running) Scenario = Catalog.Load(Scenario.Id);
    }

    private void UseDefaultScripts()
    {
        SimulatorFile = Scenario.Simulator;
        DetectorFile = Scenario.Detector;
    }

    /// <summary>
    /// Runs a simulator script, by default <see cref="SimulatorFile"/> (running another one does not change that choice);
    /// with detection the detector watches it.
    /// </summary>
    public void Start(string? file = null, bool detect = true)
    {
        lock (gate)
        {
            if (State == RunState.Running) return;
            var id = Scenario.Id;
            try { Scenario = Catalog.Load(id); }
            catch (Exception e) when (e is System.Text.Json.JsonException or IOException) { Fail($"scenario.json: {e.Message}"); return; }
            Reset();
            var path = file ?? SimulatorFile;
            detecting = detect;
            if (!languages.TryGetByFile(path, out var language) || !Catalog.Exists(id, path))
            {
                Fail($"'{path}' is not a script of this scenario.");
                return;
            }
            var source = Source(id, path);
            cancellation = new CancellationTokenSource();
            var token = cancellation.Token;
            simulation = new SimulationHost(Scenario, bus, Store, speed, token);
            State = RunState.Running;
            var host = simulation;
            Completion = Task.Run(() => RunAsync(language, source, host, token));
        }
    }

    private SourceText Source(string id, string path) => new(Catalog.Read(id, path)!, Catalog.Resolve(id, path));

    /// <summary>A session with the host object, ready for <c>import</c> (Python) from the folder of the scenario.</summary>
    private async Task<ILanguageSession> CreateSessionAsync(ILanguage language, SourceText source, string name, object host)
    {
        var session = language.CreateSession(new SessionOptions
        {
            Output = new LogWriter(this), Variables = new Dictionary<string, object?> { [name] = host },
        });
        if (language.Id == "pysharp")
        {
            var folders = new[] { Catalog.Folder(Scenario.Id), Path.GetDirectoryName(source.FileName)! }.Distinct();
            var prelude = "import sys\n" + string.Concat(folders.Select(f => $"sys.path.insert(0, {System.Text.Json.JsonSerializer.Serialize(f)})\n"));
            (await session.RunAsync(prelude)).ThrowIfFailed();
        }
        return session;
    }

    /// <summary>Error messages without the long path of the workspace.</summary>
    private string Describe(IEnumerable<Diagnostic> diagnostics)
        => string.Join('\n', diagnostics).Replace(Catalog.Folder(Scenario.Id) + Path.DirectorySeparatorChar, "");

    /// <summary>Errors of a script, without running it.</summary>
    public async Task<string> CheckAsync(string path, string text)
    {
        if (!languages.TryGetByFile(path, out var language)) return "not a script";
        await using var session = language.CreateSession();
        var errors = await session.CheckAsync(new SourceText(text, Catalog.Resolve(Scenario.Id, path)));
        return errors.Count == 0 ? "no errors found" : Describe(errors.Take(3));
    }

    public void Stop()
    {
        lock (gate) cancellation?.Cancel();
    }

    private void Reset()
    {
        bus.NewRun();
        Store.Clear();
        alarms.Clear();
        log.Clear();
        scores = [];
        simulation = null;
        nextAlarm = 1;
        Error = DetectorError = null;
    }

    private void Fail(string message)
    {
        Error = message;
        State = RunState.Failed;
        Append(message);
    }

    private async Task RunAsync(ILanguage language, SourceText source, SimulationHost host, CancellationToken token)
    {
        using var finished = new CancellationTokenSource();
        var watching = detecting ? DetectPeriodicallyAsync(finished.Token) : Task.CompletedTask;
        ExecutionResult result;
        try
        {
            await using var session = await CreateSessionAsync(language, source, "sim", host);
            // A dedicated thread: the script blocks while it paces the clock.
            result = await Task.Factory.StartNew(() => session.RunAsync(source, token).AsTask(), token,
                TaskCreationOptions.LongRunning, TaskScheduler.Default).Unwrap();
        }
        catch (Exception e) { result = ExecutionResult.Failed(new Diagnostic("LAB-RUN", e.Message)); }

        finished.Cancel();
        await watching;
        await bus.FlushAsync();
        if (detecting) await AnalyzeAsync();

        lock (gate)
        {
            if (token.IsCancellationRequested) State = RunState.Stopped;
            else if (result.Success) State = RunState.Finished;
            else Fail(Describe(result.Diagnostics));
        }
    }

    private async Task DetectPeriodicallyAsync(CancellationToken token)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        try
        {
            while (await timer.WaitForNextTickAsync(token)) await AnalyzeAsync();
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>
    /// Runs a script, as saved now, on the data received so far: by default the detector. A script that reports scores or
    /// alarms becomes the current detector; one that only prints (a report) leaves the alarms as they are.
    /// </summary>
    /// <param name="file">The script, or null for <see cref="DetectorFile"/>.</param>
    /// <param name="forgetAlarms">Replace the alarms instead of merging into them.</param>
    public async Task<string?> AnalyzeAsync(string? file = null, bool forgetAlarms = false)
    {
        await detection.WaitAsync();
        try
        {
            var id = Scenario.Id;
            var path = file ?? DetectorFile;
            if (Store.SampleCount == 0) return "there are no data yet: run a simulator first";
            if (!languages.TryGetByFile(path, out var language) || !Catalog.Exists(id, path))
            {
                DetectorError = $"'{path}' is not a script of this scenario.";
                return DetectorError;
            }

            var host = new DetectorHost(Store);
            var source = Source(id, path);
            await using var session = await CreateSessionAsync(language, source, "detect", host);
            var result = await session.RunAsync(source);
            lock (gate)
            {
                if (id != Scenario.Id) return null;
                DetectorError = result.Success ? null : Describe(result.Diagnostics);
                if (!result.Success) return DetectorError;
                if (host.Scores.Count == 0 && host.Detections.Count == 0) return $"{path} ran: no scores and no alarms";
                DetectorFile = path;
                if (forgetAlarms) { alarms.Clear(); nextAlarm = 1; }
                scores = host.Scores;
                foreach (var d in host.Detections) Merge(d);
                return $"{path} ran: {alarms.Count} alarms";
            }
        }
        catch (Exception e) { DetectorError = e.Message; return e.Message; }
        finally { detection.Release(); }
    }

    /// <summary>The same alarm seen again (same signal and message, overlapping time) updates the one already listed.</summary>
    private void Merge(Detection d)
    {
        var index = alarms.FindIndex(a => a.Signal == d.Signal && a.Message == d.Message && a.Start <= d.End && d.Start <= a.End);
        var id = index >= 0 ? alarms[index].Id : nextAlarm++;
        var alarm = new Alarm(id, d.Signal, d.Severity, d.Message, d.Start, d.End, d.PeakTime, d.PeakValue, d.PeakScore, d.Active);
        if (index >= 0) alarms[index] = alarm;
        else alarms.Add(alarm);
    }

    private void Append(string line)
    {
        lock (gate)
        {
            log.Add(line);
            if (log.Count > LogLines) log.RemoveAt(0);
        }
    }

    /// <summary>Collects what the scripts print.</summary>
    private sealed class LogWriter(LabService lab) : TextWriter
    {
        private readonly StringBuilder line = new();
        public override Encoding Encoding => Encoding.UTF8;

        public override void Write(char value)
        {
            lock (line)
            {
                if (value == '\n') { lab.Append(line.ToString()); line.Clear(); }
                else if (value != '\r') line.Append(value);
            }
        }
    }
}
