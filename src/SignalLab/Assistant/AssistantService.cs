using System.Globalization;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using SignalLab.Core;
using SignalLab.Runtime;

namespace SignalLab.Assistant;

public sealed record ChatMessage(string Role, string Content);

/// <summary>
/// The sidebar assistant: a model on Azure AI Foundry that receives, with each question, a summary of what is happening
/// (KPIs, alarms, statistics of the signals, the detector script). It reads; it cannot change anything.
/// Settings come from <c>Assistant:Endpoint/ApiKey/Model</c> or from a JSON file (<c>Assistant:ConfigPath</c>) with an
/// <c>AzureAIFoundry</c> section holding <c>Endpoint</c>, <c>ApiKey</c> and <c>ModelId</c>.
/// </summary>
public sealed class AssistantService
{
    private readonly HttpClient http;
    private readonly LabService lab;
    private readonly string? apiKey, model;
    private readonly Uri? address;

    public AssistantService(HttpClient http, LabService lab, IConfiguration configuration)
    {
        this.http = http;
        this.lab = lab;
        var endpoint = Value(configuration["Assistant:Endpoint"]);
        apiKey = Value(configuration["Assistant:ApiKey"]);
        model = Value(configuration["Assistant:Model"]);
        var path = Value(configuration["Assistant:ConfigPath"]);
        if (path is not null && File.Exists(path))
        {
            using var json = JsonDocument.Parse(File.ReadAllText(path));
            if (json.RootElement.TryGetProperty("AzureAIFoundry", out var foundry))
            {
                endpoint ??= foundry.GetProperty("Endpoint").GetString();
                apiKey ??= foundry.GetProperty("ApiKey").GetString();
                model ??= foundry.GetProperty("ModelId").GetString();
            }
        }
        if (Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps)
            address = new Uri(uri, "/openai/v1/chat/completions");

        static string? Value(string? text) => string.IsNullOrWhiteSpace(text) ? null : text;
    }

    public bool Available => address is not null && apiKey is not null && model is not null;
    public string? Model => model;

    public async Task<string> AskAsync(IReadOnlyList<ChatMessage> history, CancellationToken cancellationToken = default)
    {
        if (!Available) return "The assistant is not configured: see USAGE.md.";
        var messages = new List<object> { new { role = "system", content = Context() } };
        messages.AddRange(history.TakeLast(12).Select(m => (object)new { role = m.Role, content = m.Content }));
        using var request = new HttpRequestMessage(HttpMethod.Post, address) { Content = JsonContent.Create(new { model, messages }) };
        request.Headers.Add("api-key", apiKey);
        try
        {
            using var response = await http.SendAsync(request, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode) return $"The model answered {(int)response.StatusCode}: {body[..Math.Min(body.Length, 300)]}";
            using var json = JsonDocument.Parse(body);
            return json.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString() ?? "";
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
        {
            return $"The model could not be reached: {e.Message}";
        }
    }

    /// <summary>What the model knows about the laboratory, rebuilt at every question.</summary>
    public string Context()
    {
        var scenario = lab.Scenario;
        var kpis = lab.Kpis();
        var text = new StringBuilder();
        text.AppendLine("You are the assistant of SignalLab, a time series laboratory. A script simulates signals, publishes them on MQTT,");
        text.AppendLine("and a detector script raises alarms with MathemaSharp.TimeSeries outlier scores and hysteresis.");
        text.AppendLine("Answer in the language of the question, briefly, using only the data below. Say so when the data are not enough.");
        text.AppendLine("Plain text, no markdown.");
        text.AppendLine();
        Line(text, $"Scenario: {scenario.Name}. {scenario.Description}");
        Line(text, $"State: {lab.State}. Simulated time: {(lab.SimulatedTime is { } t ? Clock(t) : "none")}.");
        if (kpis.Oee is { } oee)
            Line(text, $"OEE {oee.Value:P1} = availability {oee.Availability:P1} x performance {oee.Performance:P1} x quality {oee.Quality:P1}; {oee.Stops} stops, {oee.DowntimeSeconds / 60:F0} min down.");
        foreach (var k in kpis.Scenario) Line(text, $"{k.Label}: {k.Value:F1} {k.Unit}");
        Line(text, $"Alarms: {kpis.Alarms} ({kpis.ActiveAlarms} active), {kpis.AlarmSeconds / 60:F0} minutes in alarm.");

        text.AppendLine("Signals (name, unit, min, mean, max, last):");
        foreach (var name in lab.Store.Signals)
        {
            if (lab.Store.Get(name) is not { Values.Length: > 0 } data) continue;
            Line(text, $"- {name} [{scenario.Info(name).Unit}] {data.Values.Min():F2} {data.Values.Average():F2} {data.Values.Max():F2} {data.Values[^1]:F2}");
        }
        text.AppendLine("Alarms, newest first (time, severity, signal, message, value and score at the peak):");
        foreach (var a in lab.Alarms.Take(30))
            Line(text, $"- {Clock(a.Start)} to {Clock(a.End)}{(a.Active ? " ACTIVE" : "")} {a.Severity} {a.Signal}: {a.Message}; value {a.PeakValue:F2}, score {a.PeakScore:F1}");

        var script = lab.IsScript(lab.DetectorFile) ? lab.Catalog.Read(scenario.Id, lab.DetectorFile) : null;
        if (script is not null)
        {
            text.AppendLine($"Detector script ({lab.DetectorFile}):");
            text.AppendLine(script[..Math.Min(script.Length, 4000)]);
        }
        return text.ToString();

        static void Line(StringBuilder builder, FormattableString line) => builder.AppendLine(line.ToString(CultureInfo.InvariantCulture));
    }

    private static string Clock(double seconds) => Components.Format.Clock(seconds);
}
