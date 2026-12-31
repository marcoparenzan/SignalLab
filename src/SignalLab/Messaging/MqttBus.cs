using System.Buffers;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using MQTTnet;
using MQTTnet.Server;
using SignalLab.Core;

namespace SignalLab.Messaging;

/// <summary>
/// An MQTT broker inside the application, the publisher the simulator uses and the listener that fills the store.
/// Topic: <c>signallab/{scenario}/{signal}</c>; payload: <c>{"t": seconds, "v": value}</c>. External MQTT clients can publish too.
/// </summary>
public sealed class MqttBus(TimeSeriesStore store, IConfiguration configuration) : IHostedService, IAsyncDisposable
{
    private const string Root = "signallab";

    private MqttServer? server;
    private IMqttClient? publisher, listener;
    private long published, received;
    private volatile int run;

    public int Port { get; } = configuration.GetValue("Mqtt:Port", 18830);
    public long Received => Interlocked.Read(ref received);
    public string? LastTopic { get; private set; }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var options = new MqttServerOptionsBuilder()
            .WithDefaultEndpoint()
            .WithDefaultEndpointBoundIPAddress(IPAddress.Loopback)
            .WithDefaultEndpointBoundIPV6Address(IPAddress.None)
            .WithDefaultEndpointPort(Port)
            .WithMaxPendingMessagesPerClient(100_000)
            .Build();
        server = new MqttServerFactory().CreateMqttServer(options);
        await server.StartAsync();

        var factory = new MqttClientFactory();
        listener = factory.CreateMqttClient();
        listener.ApplicationMessageReceivedAsync += e => { Receive(e.ApplicationMessage); return Task.CompletedTask; };
        await listener.ConnectAsync(ClientOptions("listener"), cancellationToken);
        await listener.SubscribeAsync($"{Root}/#", cancellationToken: cancellationToken);

        publisher = factory.CreateMqttClient();
        await publisher.ConnectAsync(ClientOptions("simulator"), cancellationToken);
    }

    private MqttClientOptions ClientOptions(string id) => new MqttClientOptionsBuilder()
        .WithTcpServer("127.0.0.1", Port).WithClientId($"{Root}-{id}").Build();

    /// <summary>Forgets the messages of the previous run that are still in flight.</summary>
    public void NewRun()
    {
        run++;
        Interlocked.Exchange(ref published, 0);
        Interlocked.Exchange(ref received, 0);
    }

    /// <summary>Publishes one sample. Blocks while the listener is far behind.</summary>
    public void Publish(string scenario, string signal, double time, double value, CancellationToken cancellationToken)
    {
        while (Interlocked.Read(ref published) - Received > 500)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Thread.Sleep(1);
        }
        var payload = string.Create(CultureInfo.InvariantCulture, $"{{\"t\":{time:R},\"v\":{value:R},\"run\":{run}}}");
        publisher!.PublishStringAsync($"{Root}/{scenario}/{signal}", payload, cancellationToken: cancellationToken).GetAwaiter().GetResult();
        Interlocked.Increment(ref published);
    }

    /// <summary>Waits until the listener has received everything that was published.</summary>
    public async Task FlushAsync()
    {
        for (var i = 0; i < 1000 && Received < Interlocked.Read(ref published); i++) await Task.Delay(5);
    }

    private void Receive(MqttApplicationMessage message)
    {
        var parts = message.Topic.Split('/', 3);
        if (parts.Length < 3) return;
        try
        {
            using var json = JsonDocument.Parse(Encoding.UTF8.GetString(message.Payload.ToArray()));
            var root = json.RootElement;
            if (root.TryGetProperty("run", out var r) && r.GetInt32() != run) return;
            var value = root.GetProperty("v").GetDouble();
            if (!double.IsFinite(value)) return;
            store.Add(parts[2], root.GetProperty("t").GetDouble(), value);
            LastTopic = message.Topic;
            Interlocked.Increment(ref received);
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            // A malformed message from an external publisher is ignored.
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        if (publisher is { IsConnected: true }) await publisher.DisconnectAsync(cancellationToken: cancellationToken);
        if (listener is { IsConnected: true }) await listener.DisconnectAsync(cancellationToken: cancellationToken);
        if (server is { IsStarted: true }) await server.StopAsync();
    }

    public ValueTask DisposeAsync()
    {
        publisher?.Dispose();
        listener?.Dispose();
        server?.Dispose();
        return ValueTask.CompletedTask;
    }
}
