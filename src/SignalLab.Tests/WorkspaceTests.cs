using CodeSharp;
using Microsoft.Extensions.Configuration;
using PySharp.CodeSharp;
using SignalLab.Core;
using SignalLab.Messaging;
using SignalLab.Runtime;
using SignalLab.Scripting;

namespace SignalLab.Tests;

/// <summary>Files of a scenario, imports between scripts and running a script of choice.</summary>
public sealed class WorkspaceTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("signallab").FullName;

    public void Dispose() => Directory.Delete(folder, true);

    private async Task<(LabService, MqttBus, ScenarioCatalog)> CreateAsync(int port)
    {
        var catalog = new ScenarioCatalog(folder);
        catalog.Create("demo");
        var store = new TimeSeriesStore();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Mqtt:Port"] = port.ToString() }).Build();
        var bus = new MqttBus(store, configuration);
        await bus.StartAsync(default);
        var languages = new LanguageRegistry().Register(new PySharpLanguage()).Register(new CSharpScriptLanguage()).Register(new MatSharpScriptLanguage());
        return (new LabService(catalog, store, bus, languages) { Speed = 0 }, bus, catalog);
    }

    [Theory]
    [InlineData("main.py", "lib/model.py", "def level():\n    return 5\n", "from lib.model import level\nwhile sim.running:\n    sim.publish('demo/value', level())\n    sim.step()\n", 18851)]
    [InlineData("main.csx", "lib/model.csx", "double Level() => 5;\n", "#load \"lib/model.csx\"\nwhile (sim.running) { sim.publish(\"demo/value\", Level()); sim.step(); }\n", 18852)]
    public async Task AScriptUsesAnotherFileAndSeesItsChanges(string main, string module, string moduleText, string mainText, int port)
    {
        var (lab, bus, catalog) = await CreateAsync(port);
        await using var _ = bus;
        catalog.CreateFile("demo", module, moduleText);
        catalog.CreateFile("demo", main, mainText);

        async Task<double> LastValueAsync()
        {
            lab.Start(main, detect: false);
            await lab.Completion.WaitAsync(TimeSpan.FromMinutes(1));
            Assert.Null(lab.Error);
            return lab.Store.Get("demo/value")!.Values[^1];
        }

        Assert.Equal(5, await LastValueAsync());
        Assert.Empty(lab.Alarms);
        await Task.Delay(50);
        catalog.Write("demo", module, moduleText.Replace("5", "7"));
        Assert.Equal(7, await LastValueAsync());
        await bus.StopAsync(default);
    }

    [Fact]
    public async Task AReportLeavesTheAlarmsAndAnotherDetectorReplacesThem()
    {
        var (lab, bus, catalog) = await CreateAsync(18853);
        await using var _ = bus;
        lab.Start();
        await lab.Completion.WaitAsync(TimeSpan.FromMinutes(1));
        Assert.Single(lab.Alarms);

        catalog.CreateFile("demo", "report.py", "print('samples', len(detect.values('demo/value')))\n");
        await lab.AnalyzeAsync("report.py", forgetAlarms: true);
        Assert.Single(lab.Alarms);
        Assert.Equal("detector.py", lab.DetectorFile);
        Assert.Contains("samples 720", lab.Log);

        catalog.CreateFile("demo", "quiet.py", "detect.score('demo/value', [0.0] * len(detect.values('demo/value')), 5.0, 2.0)\n");
        await lab.AnalyzeAsync("quiet.py", forgetAlarms: true);
        Assert.Empty(lab.Alarms);
        Assert.Equal("quiet.py", lab.DetectorFile);
        await bus.StopAsync(default);
    }

    [Fact]
    public async Task TheDefaultScriptIsSavedInTheScenario()
    {
        var (lab, bus, catalog) = await CreateAsync(18854);
        await using var _ = bus;
        lab.SetDefault("detector.csx", simulator: false);
        Assert.Equal("detector.csx", catalog.Load("demo").Detector);
        Assert.Equal("simulator.py", catalog.Load("demo").Simulator);
        await bus.StopAsync(default);
    }

    [Theory]
    [InlineData("../outside.py")]
    [InlineData("lib/../../outside.py")]
    [InlineData("C:/outside.py")]
    [InlineData("/outside.py")]
    [InlineData(".trash/x.py")]
    [InlineData("")]
    public void PathsStayInsideTheScenario(string path)
    {
        var catalog = new ScenarioCatalog(folder);
        catalog.Create("demo");
        Assert.Throws<ArgumentException>(() => catalog.Write("demo", path, "x"));
    }

    [Fact]
    public void FilesAreRenamedAndRemovedToTheTrash()
    {
        var catalog = new ScenarioCatalog(folder);
        catalog.Create("demo");
        catalog.CreateFile("demo", "lib/a.py", "a = 1");
        catalog.Rename("demo", "lib/a.py", "lib/b.py");
        Assert.Contains(catalog.Files("demo"), f => f.Path == "lib/b.py" && !f.IsFolder);

        catalog.Delete("demo", "lib");
        Assert.DoesNotContain(catalog.Files("demo"), f => f.Path.StartsWith("lib"));
        Assert.Single(Directory.GetFiles(Path.Combine(folder, ".trash"), "b.py", SearchOption.AllDirectories));
        Assert.Throws<InvalidOperationException>(() => catalog.Delete("demo", "scenario.json"));
        Assert.Throws<InvalidOperationException>(() => catalog.Write("demo", "scenario.json", "{ not json"));
    }
}
