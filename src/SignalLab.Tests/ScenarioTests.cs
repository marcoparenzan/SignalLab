using CodeSharp;
using Microsoft.Extensions.Configuration;
using PySharp.CodeSharp;
using SignalLab.Core;
using SignalLab.Messaging;
using SignalLab.Runtime;
using SignalLab.Scripting;
using Xunit.Abstractions;

namespace SignalLab.Tests;

/// <summary>Every shipped scenario, end to end: script, MQTT, store, detector, alarms. No browser involved.</summary>
public class ScenarioTests(ITestOutputHelper output)
{
    /// <summary>The three languages use the same random sequence: they must produce the same data.</summary>
    [Theory]
    [InlineData("1-pv-plant", 18865)]
    [InlineData("2-motor-line", 18866)]
    [InlineData("3-building-load", 18867)]
    public async Task TheThreeLanguagesSimulateTheSameData(string scenario, int port)
    {
        var (lab, bus) = await CreateAsync(port);
        await using var _ = bus;
        lab.Select(scenario);
        Dictionary<string, double[]>? reference = null;
        foreach (var language in new[] { "pysharp", "csharp", "matsharp" })
        {
            lab.Start(Scripts(language).Simulator, detect: false);
            await lab.Completion.WaitAsync(TimeSpan.FromMinutes(3));
            Assert.Null(lab.Error);
            var data = lab.Store.Signals.ToDictionary(s => s, s => lab.Store.Get(s)!.Values);
            if (reference is null) { reference = data; continue; }
            Assert.Equal(reference.Keys, data.Keys);
            foreach (var (signal, values) in reference)
            {
                Assert.Equal(values.Length, data[signal].Length);
                for (var i = 0; i < values.Length; i++) Assert.Equal(values[i], data[signal][i], 1e-9);
            }
        }
        await bus.StopAsync(default);
    }

    private static string Root()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "scenarios", "1-pv-plant", "scenario.json")))
            folder = folder.Parent;
        // With artifacts outside the sources, the scenarios are the ones copied next to the tests.
        return Path.Combine(folder?.FullName ?? throw new DirectoryNotFoundException("scenarios"), "scenarios");
    }

    private static (string Simulator, string Detector) Scripts(string language)
        => language switch
        {
            "csharp" => ("simulator.csx", "detector.csx"),
            "matsharp" => ("simulator.m", "detector.m"),
            _ => ("simulator.py", "detector.py"),
        };

    private static async Task<(LabService, MqttBus)> CreateAsync(int port)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Mqtt:Port"] = port.ToString() }).Build();
        var store = new TimeSeriesStore();
        var bus = new MqttBus(store, configuration);
        await bus.StartAsync(default);
        var languages = new LanguageRegistry().Register(new PySharpLanguage()).Register(new CSharpScriptLanguage()).Register(new MatSharpScriptLanguage());
        return (new LabService(new ScenarioCatalog(Root()), store, bus, languages) { Speed = 0 }, bus);
    }

    [Theory]
    [InlineData("1-pv-plant", "pysharp", 18841)]
    [InlineData("1-pv-plant", "csharp", 18842)]
    [InlineData("2-motor-line", "pysharp", 18843)]
    [InlineData("2-motor-line", "csharp", 18844)]
    [InlineData("3-building-load", "pysharp", 18845)]
    [InlineData("3-building-load", "csharp", 18846)]
    [InlineData("1-pv-plant", "matsharp", 18861)]
    [InlineData("2-motor-line", "matsharp", 18862)]
    [InlineData("3-building-load", "matsharp", 18863)]
    public async Task DetectorFindsTheInjectedAnomalies(string scenario, string language, int port)
    {
        var (lab, bus) = await CreateAsync(port);
        await using var _ = bus;
        lab.Select(scenario);
        (lab.SimulatorFile, lab.DetectorFile) = Scripts(language);

        lab.Start();
        await lab.Completion.WaitAsync(TimeSpan.FromMinutes(3));

        var kpis = lab.Kpis();
        output.WriteLine($"{lab.State} samples={lab.Store.SampleCount} precision={kpis.Quality.Precision:P0} recall={kpis.Quality.Recall:P0} oee={kpis.Oee?.Value:P1}");
        foreach (var t in lab.Store.Truths) output.WriteLine($"truth {t.Signal} {t.Kind} {t.Start / 3600:F2}-{t.End / 3600:F2}");
        foreach (var a in lab.Alarms) output.WriteLine($"alarm {a.Signal} {a.Severity} {a.Message} {a.Start / 3600:F2}-{a.End / 3600:F2} score={a.PeakScore:F1} active={a.Active}");
        output.WriteLine(lab.Log);
        output.WriteLine($"ERROR={lab.Error} DETECTOR={lab.DetectorError}");
        Assert.Null(lab.Error);
        Assert.Null(lab.DetectorError);
        Assert.Equal(RunState.Finished, lab.State);
        Assert.Equal(1, kpis.Quality.Recall);
        Assert.True(kpis.Quality.Precision >= 0.8, $"precision {kpis.Quality.Precision}");
        await bus.StopAsync(default);
    }

    [Fact]
    public async Task StopInterruptsAPythonSimulator()
    {
        var (lab, bus) = await CreateAsync(18847);
        await using var _ = bus;
        lab.Speed = 60;
        lab.Start();
        await Task.Delay(1500);
        lab.Stop();
        await lab.Completion.WaitAsync(TimeSpan.FromSeconds(20));
        Assert.Equal(RunState.Stopped, lab.State);
        Assert.True(lab.Store.SampleCount > 0);
        await bus.StopAsync(default);
    }

    /// <summary>A scenario starts at 06:00: the pacing must count from there, not from midnight.</summary>
    [Fact]
    public async Task APacedRunAdvancesFromTheFirstSecond()
    {
        var (lab, bus) = await CreateAsync(18850);
        await using var _ = bus;
        lab.Select("2-motor-line");
        lab.Speed = 600;
        lab.Start();
        await Task.Delay(3000);
        var progress = lab.Progress;
        lab.Stop();
        await lab.Completion.WaitAsync(TimeSpan.FromSeconds(20));
        // 3 s at 600x are 30 of the 480 minutes of the shift.
        Assert.InRange(progress, 0.02, 0.10);
        await bus.StopAsync(default);
    }

    [Theory]
    [InlineData("pysharp", 18848)]
    [InlineData("csharp", 18849)]
    [InlineData("matsharp", 18864)]
    public async Task ANewScenarioRunsAsCreated(string language, int port)
    {
        var folder = Directory.CreateTempSubdirectory("signallab").FullName;
        var catalog = new ScenarioCatalog(folder);
        var created = catalog.Create("My first test");
        var store = new TimeSeriesStore();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Mqtt:Port"] = port.ToString() }).Build();
        await using var bus = new MqttBus(store, configuration);
        await bus.StartAsync(default);
        var languages = new LanguageRegistry().Register(new PySharpLanguage()).Register(new CSharpScriptLanguage()).Register(new MatSharpScriptLanguage());
        var lab = new LabService(catalog, store, bus, languages) { Speed = 0 };
        (lab.SimulatorFile, lab.DetectorFile) = Scripts(language);

        lab.Start();
        await lab.Completion.WaitAsync(TimeSpan.FromMinutes(1));

        Assert.Equal("my-first-test", created.Id);
        output.WriteLine($"ERROR={lab.Error} DETECTOR={lab.DetectorError}");
        Assert.Null(lab.Error);
        Assert.Null(lab.DetectorError);
        Assert.Single(lab.Alarms);
        await bus.StopAsync(default);
        Directory.Delete(folder, true);
    }
}
