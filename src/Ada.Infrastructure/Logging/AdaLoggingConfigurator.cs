using Microsoft.Extensions.Configuration;
using Serilog;
using Serilog.Events;

namespace Ada.Infrastructure.Logging;

/// <summary>
/// Builds Ada's Serilog configuration. Console logging only for this development MVP; a sink
/// can be added here later without touching call sites.
/// </summary>
public static class AdaLoggingConfigurator
{
    public static LoggerConfiguration Configure(LoggerConfiguration loggerConfiguration, IConfiguration configuration)
    {
        // Defaults set first, then ReadFrom.Configuration last so a Serilog:MinimumLevel:*
        // value in appsettings.json or an environment variable (e.g. Serilog__MinimumLevel__Default)
        // can actually override them — Serilog's fluent API is last-call-wins per pipeline slot,
        // so config must be applied after the hardcoded baseline, not before it.
        return loggerConfiguration
            .MinimumLevel.Information()
            .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
            .ReadFrom.Configuration(configuration)
            .Enrich.FromLogContext()
            .WriteTo.Console(
                outputTemplate:
                "[{Timestamp:HH:mm:ss} {Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}");
    }
}
