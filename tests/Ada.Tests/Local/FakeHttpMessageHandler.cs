using System.Net;

namespace Ada.Tests.Local;

/// <summary>Minimal scripted HttpMessageHandler so HTTP client wrappers can be tested without a real server.</summary>
internal sealed class FakeHttpMessageHandler : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;

    public FakeHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
    {
        _responder = responder;
    }

    public static FakeHttpMessageHandler ReturningStatus(HttpStatusCode statusCode, string body = "") =>
        new(_ => new HttpResponseMessage(statusCode) { Content = new StringContent(body) });

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromResult(_responder(request));
}
