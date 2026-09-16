using System.Net;
using Ada.Voice.Local;

namespace Ada.Tests.Local;

public class OllamaClientTests
{
    private static OllamaClient CreateClient(FakeHttpMessageHandler handler)
    {
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("http://localhost:11434") };
        return new OllamaClient(httpClient);
    }

    [Fact]
    public async Task ChatAsync_ReturnsAssistantMessageContent()
    {
        var handler = new FakeHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"message":{"role":"assistant","content":"{\"response\":\"Merhaba!\"}"}}"""),
        });
        var client = CreateClient(handler);

        var result = await client.ChatAsync("qwen3:8b", [("system", "sen Ada'sın"), ("user", "merhaba")], CancellationToken.None);

        Assert.Equal("""{"response":"Merhaba!"}""", result);
    }

    [Fact]
    public async Task ChatAsync_Throws_WhenOllamaReturnsError()
    {
        var handler = FakeHttpMessageHandler.ReturningStatus(HttpStatusCode.NotFound, "model 'qwen3:8b' not found");
        var client = CreateClient(handler);

        var ex = await Assert.ThrowsAsync<LocalAiProviderException>(
            () => client.ChatAsync("qwen3:8b", [("user", "merhaba")], CancellationToken.None));

        Assert.Contains("qwen3:8b", ex.Message);
    }

    [Fact]
    public async Task ChatAsync_Throws_WhenResponseHasNoMessage()
    {
        var handler = new FakeHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{}"),
        });
        var client = CreateClient(handler);

        await Assert.ThrowsAsync<LocalAiProviderException>(
            () => client.ChatAsync("qwen3:8b", [("user", "merhaba")], CancellationToken.None));
    }

    [Fact]
    public async Task IsAvailableAsync_ReturnsTrue_WhenVersionEndpointSucceeds()
    {
        var handler = new FakeHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"version":"0.34.1"}"""),
        });
        var client = CreateClient(handler);

        Assert.True(await client.IsAvailableAsync(CancellationToken.None));
    }

    [Fact]
    public async Task IsAvailableAsync_ReturnsFalse_WithoutThrowing_WhenOllamaIsUnreachable()
    {
        var handler = new FakeHttpMessageHandler(_ => throw new HttpRequestException("connection refused"));
        var client = CreateClient(handler);

        Assert.False(await client.IsAvailableAsync(CancellationToken.None));
    }
}
