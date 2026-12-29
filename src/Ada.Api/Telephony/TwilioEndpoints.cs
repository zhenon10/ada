using Ada.Core.Abstractions;

namespace Ada.Api.Telephony;

/// <summary>
/// Inbound-call telephony entry points for Twilio:
/// <list type="bullet">
/// <item><c>POST /twilio/incoming</c> — the Voice webhook Twilio calls when a call comes in.
/// Returns TwiML that opens a bidirectional media stream back to <c>/twilio/media</c>.</item>
/// <item><c>/twilio/media</c> — the WebSocket Twilio connects to, bridged to a voice session by
/// <see cref="TwilioMediaStreamHandler"/>.</item>
/// </list>
/// This is the minimal inbound path (the time-to-market beachhead): a caller dials a Twilio
/// number, Twilio hits the webhook, and their audio is bridged straight into the existing Ada
/// voice pipeline. Outbound dialing and İYS/consent handling are deliberately not here yet.
/// </summary>
public static class TwilioEndpoints
{
    public static WebApplication MapTwilioTelephony(this WebApplication app)
    {
        // Twilio posts an application/x-www-form-urlencoded body; we don't need any of it for the
        // basic bridge, so we just answer with the stream-connect TwiML.
        app.MapPost("/twilio/incoming", (HttpContext context, IConfiguration config) =>
        {
            var streamUrl = BuildMediaStreamUrl(context, config);
            var twiml =
                $"""
                <?xml version="1.0" encoding="UTF-8"?>
                <Response>
                  <Connect>
                    <Stream url="{streamUrl}" />
                  </Connect>
                </Response>
                """;

            return Results.Content(twiml, "text/xml");
        });

        app.Map("/twilio/media", async (
            HttpContext context,
            IConversationSessionFactory sessionFactory,
            ILoggerFactory loggerFactory) =>
        {
            var logger = loggerFactory.CreateLogger("Ada.Api.Telephony");

            if (!context.WebSockets.IsWebSocketRequest)
            {
                context.Response.StatusCode = StatusCodes.Status400BadRequest;
                await context.Response.WriteAsync("Expected a WebSocket request.");
                return;
            }

            using var socket = await context.WebSockets.AcceptWebSocketAsync();
            var handler = new TwilioMediaStreamHandler(socket, sessionFactory, logger);
            await handler.RunAsync(context.RequestAborted);
        });

        return app;
    }

    /// <summary>
    /// Builds the <c>wss://…/twilio/media</c> URL Twilio should stream to. Defaults to the host
    /// Twilio reached us on (correct behind an ngrok/Cloudflare tunnel, which forwards Host), but
    /// can be pinned via <c>Telephony:PublicBaseUrl</c> for deployments where the public origin
    /// differs from the request Host.
    /// </summary>
    private static string BuildMediaStreamUrl(HttpContext context, IConfiguration config)
    {
        var configured = config["Telephony:PublicBaseUrl"];
        if (!string.IsNullOrWhiteSpace(configured))
        {
            var baseUrl = configured.TrimEnd('/');
            // Normalize http(s) → ws(s); accept a bare host too.
            baseUrl = baseUrl
                .Replace("https://", "wss://", StringComparison.OrdinalIgnoreCase)
                .Replace("http://", "ws://", StringComparison.OrdinalIgnoreCase);
            if (!baseUrl.StartsWith("ws", StringComparison.OrdinalIgnoreCase))
            {
                baseUrl = "wss://" + baseUrl;
            }

            return $"{baseUrl}/twilio/media";
        }

        return $"wss://{context.Request.Host.Value}/twilio/media";
    }
}
