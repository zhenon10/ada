using Ada.Api.Health;
using Ada.Api.Telephony;
using Ada.Api.Voice;
using Ada.Core;
using Ada.Infrastructure.Logging;
using Ada.Voice;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

builder.Configuration.AddEnvironmentVariables();

// The spec calls for flat OPENAI_API_KEY / OPENAI_REALTIME_MODEL environment variables rather
// than the "OpenAI__ApiKey" double-underscore form .NET's environment provider expects, so map
// them explicitly onto the strongly-typed OpenAI options' configuration keys.
builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
{
    ["OpenAI:ApiKey"] = Environment.GetEnvironmentVariable("OPENAI_API_KEY"),
    ["OpenAI:RealtimeModel"] = Environment.GetEnvironmentVariable("OPENAI_REALTIME_MODEL"),
}.Where(kv => kv.Value is not null).ToDictionary(kv => kv.Key, kv => kv.Value));

builder.Host.UseSerilog((context, services, loggerConfiguration) =>
    AdaLoggingConfigurator.Configure(loggerConfiguration, context.Configuration));

builder.Services.AddAdaCore(builder.Configuration);
builder.Services.AddAdaVoice(builder.Configuration);

var app = builder.Build();

app.UseWebSockets(new WebSocketOptions
{
    KeepAliveInterval = TimeSpan.FromSeconds(30),
});

app.UseDefaultFiles();
app.UseStaticFiles();

app.MapAdaHealth();
app.MapLocalAiHealth();
app.MapVoiceWebSocket();
app.MapTwilioTelephony();

app.Run();

// Exposed for WebApplicationFactory-based integration tests.
public partial class Program;
