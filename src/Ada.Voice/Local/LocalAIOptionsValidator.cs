using Microsoft.Extensions.Options;

namespace Ada.Voice.Local;

public sealed class LocalAIOptionsValidator : IValidateOptions<LocalAIOptions>
{
    public ValidateOptionsResult Validate(string? name, LocalAIOptions options)
    {
        if (!options.Enabled)
        {
            // Nothing else needs to be valid if the local provider isn't going to be used.
            return ValidateOptionsResult.Success;
        }

        var failures = new List<string>();

        if (string.IsNullOrWhiteSpace(options.LlmModel))
        {
            failures.Add("Ada:LocalAI:LlmModel is required when Ada:LocalAI:Enabled is true.");
        }

        if (!Uri.TryCreate(options.LlmBaseUrl, UriKind.Absolute, out var llmUri) ||
            llmUri.Scheme is not ("http" or "https"))
        {
            failures.Add($"Ada:LocalAI:LlmBaseUrl is not a valid absolute http(s) URL: '{options.LlmBaseUrl}'.");
        }

        if (!Uri.TryCreate(options.LocalServiceBaseUrl, UriKind.Absolute, out var serviceUri) ||
            serviceUri.Scheme is not ("http" or "https"))
        {
            failures.Add($"Ada:LocalAI:LocalServiceBaseUrl is not a valid absolute http(s) URL: '{options.LocalServiceBaseUrl}'.");
        }

        if (string.IsNullOrWhiteSpace(options.VadModelPath))
        {
            failures.Add("Ada:LocalAI:VadModelPath is required when Ada:LocalAI:Enabled is true.");
        }
        else if (!File.Exists(options.VadModelPath))
        {
            failures.Add($"Ada:LocalAI:VadModelPath does not point to an existing file: '{options.VadModelPath}'.");
        }

        if (options.VadSilenceDurationMs <= 0)
        {
            failures.Add("Ada:LocalAI:VadSilenceDurationMs must be positive.");
        }

        return failures.Count > 0
            ? ValidateOptionsResult.Fail(failures)
            : ValidateOptionsResult.Success;
    }
}
