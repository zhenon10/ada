using Ada.Core.Abstractions;

namespace Ada.Api.Voice;

public static class VoiceWebSocketEndpoint
{
    public static WebApplication MapVoiceWebSocket(this WebApplication app)
    {
        app.Map("/ws/voice", async (
            HttpContext context,
            IConversationSessionFactory sessionFactory,
            ILoggerFactory loggerFactory) =>
        {
            var logger = loggerFactory.CreateLogger("Ada.Api.VoiceWebSocket");

            if (!context.WebSockets.IsWebSocketRequest)
            {
                context.Response.StatusCode = StatusCodes.Status400BadRequest;
                await context.Response.WriteAsync("Expected a WebSocket request.");
                return;
            }

            if (!IsOriginAllowed(context))
            {
                logger.LogWarning("Rejected WebSocket connection with disallowed Origin: {Origin}", context.Request.Headers.Origin.ToString());
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }

            var sessionId = Guid.NewGuid().ToString("N");
            using var socket = await context.WebSockets.AcceptWebSocketAsync();

            logger.LogInformation("Voice WebSocket connected: session {SessionId}", sessionId);

            var session = sessionFactory.Create(sessionId);
            var handler = new VoiceConnectionHandler(socket, session, logger);
            await handler.RunAsync(context.RequestAborted);

            logger.LogInformation("Voice WebSocket disconnected: session {SessionId}", sessionId);
        });

        return app;
    }

    /// <summary>
    /// Rejects cross-origin WebSocket upgrade attempts. Browsers send an Origin header on
    /// WebSocket handshakes; non-browser tools (curl, tests) typically omit it and are allowed
    /// through, which keeps local development and automated testing simple.
    /// </summary>
    private static bool IsOriginAllowed(HttpContext context)
    {
        var origin = context.Request.Headers.Origin.ToString();
        if (string.IsNullOrEmpty(origin))
        {
            return true;
        }

        if (!Uri.TryCreate(origin, UriKind.Absolute, out var originUri))
        {
            return false;
        }

        return originUri.Host.Equals(context.Request.Host.Host, StringComparison.OrdinalIgnoreCase);
    }
}
