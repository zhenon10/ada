namespace Ada.Api.Health;

public static class HealthEndpoint
{
    public static WebApplication MapAdaHealth(this WebApplication app)
    {
        app.MapGet("/health", () => Results.Ok(new
        {
            status = "ok",
            service = "Ada.Api",
            timestampUtc = DateTimeOffset.UtcNow,
        }));

        return app;
    }
}
