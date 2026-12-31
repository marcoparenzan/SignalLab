using System.Collections.Concurrent;
using CodeSharp;
using MathemaSharp.TimeSeries;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Scripting;
using Microsoft.CodeAnalysis.Scripting;

namespace SignalLab.Scripting;

/// <summary>The variables a C# script sees. They have the same names as in the Python scripts.</summary>
public sealed class ScriptGlobals
{
    public SimulationHost sim = null!;
    public DetectorHost detect = null!;
    internal TextWriter Output = TextWriter.Null;

    public void print(object? value) => Output.WriteLine(value);
}

/// <summary>
/// C# scripts (Roslyn) behind the same CodeSharp contract as PySharp. Each run is independent: nothing survives between runs.
/// </summary>
public sealed class CSharpScriptLanguage : ILanguage
{
    private readonly ConcurrentDictionary<string, Script<object>> cache = new();

    private static readonly ScriptOptions Options = ScriptOptions.Default
        .AddReferences(typeof(ScriptGlobals).Assembly, typeof(OutlierScores).Assembly)
        .AddImports("System", "System.Linq", "System.Collections.Generic", "MathemaSharp.TimeSeries");

    public string Id => "csharp";
    public string DisplayName => "C#";
    public string Version => "script";
    public IReadOnlyList<string> FileExtensions { get; } = [".csx"];
    public LanguageCapabilities Capabilities => LanguageCapabilities.Check;
    public ILanguageSession CreateSession(SessionOptions? options = null) => new Session(this, options ?? new());

    /// <summary>
    /// <c>#load "file.csx"</c> is resolved next to the running script (give the full path as file name). The cache key
    /// includes the other scripts of that folder, so that editing a loaded file is picked up.
    /// </summary>
    private Script<object> Compile(SourceText source)
    {
        if (cache.Count > 64) cache.Clear();
        var folder = Path.IsPathFullyQualified(source.FileName) ? Path.GetDirectoryName(source.FileName)! : null;
        var options = Options.WithFilePath(source.FileName);
        var key = source.FileName + "\n" + source.Text;
        if (folder is not null)
        {
            options = options.WithSourceResolver(new SourceFileResolver([folder], folder));
            if (source.Text.Contains("#load"))
                foreach (var file in Directory.EnumerateFiles(folder, "*.csx", SearchOption.AllDirectories))
                    key += $"\n{file}@{File.GetLastWriteTimeUtc(file).Ticks}";
        }
        return cache.GetOrAdd(key, _ => CSharpScript.Create<object>(source.Text, options, typeof(ScriptGlobals)));
    }

    private sealed class Session : ILanguageSession
    {
        private readonly CSharpScriptLanguage language;
        private readonly ScriptGlobals globals = new();

        public Session(CSharpScriptLanguage language, SessionOptions options)
        {
            this.language = language;
            globals.Output = options.Output ?? Console.Out;
            foreach (var (name, value) in options.Variables ?? new Dictionary<string, object?>()) SetVariable(name, value);
        }

        public ILanguage Language => language;

        public IReadOnlyDictionary<string, object?> Variables => new Dictionary<string, object?> { ["sim"] = globals.sim, ["detect"] = globals.detect };

        public void SetVariable(string name, object? value)
        {
            if (name == "sim") globals.sim = (SimulationHost)value!;
            else if (name == "detect") globals.detect = (DetectorHost)value!;
            else throw new ArgumentException($"A C# script has only the variables 'sim' and 'detect', not '{name}'.", nameof(name));
        }

        public ValueTask<IReadOnlyList<Diagnostic>> CheckAsync(SourceText source, CancellationToken cancellationToken = default)
            => ValueTask.FromResult<IReadOnlyList<Diagnostic>>(
                [.. language.Compile(source).Compile(cancellationToken).Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error)
                    .Select(d => Map(d, source.FileName))]);

        public async ValueTask<ExecutionResult> RunAsync(SourceText source, CancellationToken cancellationToken = default)
        {
            var errors = await CheckAsync(source, cancellationToken);
            if (errors.Count > 0) return ExecutionResult.Failed([.. errors]);
            try
            {
                await language.Compile(source).RunAsync(globals, cancellationToken: cancellationToken);
                return ExecutionResult.Ok();
            }
            catch (Exception e) { return ExecutionResult.Failed(new Diagnostic("CS-RUNTIME", e.Message)); }
        }

        public ValueTask<ExecutionResult> EvaluateAsync(SourceText expression, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;

        private static Diagnostic Map(Microsoft.CodeAnalysis.Diagnostic d, string file)
        {
            var position = d.Location.GetLineSpan().StartLinePosition;
            return new Diagnostic(d.Id, d.GetMessage(), CodeSharp.DiagnosticSeverity.Error, new SourceSpan(file, position.Line + 1, position.Character + 1));
        }
    }
}
