namespace Ada.Voice;

/// <summary>
/// Base type for failures talking to the OpenAI Realtime API, so callers can distinguish
/// provider failures from other errors without depending on OpenAI-specific exception types.
/// </summary>
public class OpenAIVoiceProviderException : Exception
{
    public OpenAIVoiceProviderException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// Thrown when the WebSocket handshake to OpenAI fails because of an invalid or rejected API key.
/// </summary>
public sealed class OpenAIAuthenticationException : OpenAIVoiceProviderException
{
    public OpenAIAuthenticationException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// Thrown when the WebSocket connection to OpenAI cannot be established for reasons other than
/// authentication (network failure, DNS, TLS, timeout, etc.).
/// </summary>
public sealed class OpenAIConnectionException : OpenAIVoiceProviderException
{
    public OpenAIConnectionException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
