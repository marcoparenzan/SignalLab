using CodeSharp;
using PySharp.CodeSharp;
using SignalLab.Assistant;
using SignalLab.Components;
using SignalLab.Core;
using SignalLab.Messaging;
using SignalLab.Runtime;
using SignalLab.Scripting;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddSingleton<TimeSeriesStore>();
builder.Services.AddSingleton(new ScenarioCatalog(Path.Combine(builder.Environment.ContentRootPath, "scenarios")));
builder.Services.AddSingleton<MqttBus>();
builder.Services.AddHostedService(services => services.GetRequiredService<MqttBus>());
builder.Services.AddSingleton(new LanguageRegistry().Register(new PySharpLanguage()).Register(new CSharpScriptLanguage()).Register(new MatSharpScriptLanguage()));
builder.Services.AddSingleton<LabService>();
builder.Services.AddScoped<EditorSession>();
builder.Services.AddHttpClient<AssistantService>(client => client.Timeout = TimeSpan.FromMinutes(2));

var app = builder.Build();

app.UseAntiforgery();
app.MapStaticAssets();
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();

app.Run();
