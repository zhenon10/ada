using System.Net;
using Ada.Voice.Local;

namespace Ada.Tests.Local;

public class LocalAiServiceClientTests
{
    private static LocalAiServiceClient CreateClient(FakeHttpMessageHandler handler)
    {
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("http://localhost:8100") };
        return new LocalAiServiceClient(httpClient);
    }

    [Fact]
    public async Task TranscribeAsync_ReturnsTurkishTranscript_FromSttResponse()
    {
        var handler = new FakeHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"text":"Merhaba Ada, ben bir oto servis işletiyorum.","ms":420}"""),
        });
        var client = CreateClient(handler);

        var transcript = await client.TranscribeAsync(new byte[] { 1, 2, 3, 4 }, CancellationToken.None);

        Assert.Equal("Merhaba Ada, ben bir oto servis işletiyorum.", transcript);
    }

    [Fact]
    public async Task TranscribeAsync_ReturnsEmptyString_ForEmptyTranscript()
    {
        var handler = new FakeHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"text":"","ms":10}"""),
        });
        var client = CreateClient(handler);

        var transcript = await client.TranscribeAsync(new byte[] { 0, 0 }, CancellationToken.None);

        Assert.Equal(string.Empty, transcript);
    }

    [Fact]
    public async Task TranscribeAsync_Throws_WhenServiceReturnsError()
    {
        var handler = FakeHttpMessageHandler.ReturningStatus(HttpStatusCode.ServiceUnavailable, "STT model not loaded");
        var client = CreateClient(handler);

        await Assert.ThrowsAsync<LocalAiProviderException>(
            () => client.TranscribeAsync(new byte[] { 1, 2 }, CancellationToken.None));
    }

    [Fact]
    public async Task SynthesizeAsync_ReturnsAudioBytesAndSampleRate()
    {
        var audioBytes = new byte[] { 10, 20, 30, 40 };
        var handler = new FakeHttpMessageHandler(_ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(audioBytes),
            };
            response.Headers.Add("X-Sample-Rate", "22050");
            return response;
        });
        var client = CreateClient(handler);

        var (audio, sampleRate) = await client.SynthesizeAsync("Merhaba", CancellationToken.None);

        Assert.Equal(audioBytes, audio);
        Assert.Equal(22050, sampleRate);
    }

    [Fact]
    public async Task SynthesizeAsync_Throws_WhenServiceReturnsError()
    {
        var handler = FakeHttpMessageHandler.ReturningStatus(HttpStatusCode.BadGateway, "piper.exe failed");
        var client = CreateClient(handler);

        await Assert.ThrowsAsync<LocalAiProviderException>(
            () => client.SynthesizeAsync("Merhaba", CancellationToken.None));
    }

    [Fact]
    public async Task GetHealthAsync_ReportsSttAndTtsStatus_FromHealthResponse()
    {
        var handler = new FakeHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"stt":{"ok":true,"model":"small"},"tts":{"ok":false,"voice":"tr_TR-dfki-medium"}}"""),
        });
        var client = CreateClient(handler);

        var health = await client.GetHealthAsync(CancellationToken.None);

        Assert.True(health.SttOk);
        Assert.False(health.TtsOk);
    }

    [Fact]
    public async Task GetHealthAsync_ReportsUnreachable_WithoutThrowing_WhenServiceIsDown()
    {
        var handler = new FakeHttpMessageHandler(_ => throw new HttpRequestException("connection refused"));
        var client = CreateClient(handler);

        var health = await client.GetHealthAsync(CancellationToken.None);

        Assert.False(health.ServiceReachable);
        Assert.False(health.SttOk);
        Assert.False(health.TtsOk);
        Assert.NotNull(health.Error);
    }
}
