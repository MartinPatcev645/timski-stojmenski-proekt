using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SeismicEEGAnalyzer.Configuration;

namespace SeismicEEGAnalyzer.Services;

/// <summary>
/// Generates comparison summaries via the Hugging Face router chat completions API.
/// </summary>
public sealed class RouterSummarizationService
{
    private readonly HttpClient _httpClient;
    private readonly HuggingFaceOptions _hfOptions;
    private readonly ResolvedHuggingFaceCredentials _credentials;
    private readonly SemanticKernelOptions _skOptions;
    private readonly ILogger<RouterSummarizationService> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="RouterSummarizationService"/> class.
    /// </summary>
    public RouterSummarizationService(
        HttpClient httpClient,
        IOptions<HuggingFaceOptions> hfOptions,
        ResolvedHuggingFaceCredentials credentials,
        IOptions<SemanticKernelOptions> skOptions,
        ILogger<RouterSummarizationService> logger)
    {
        _httpClient = httpClient;
        _hfOptions = hfOptions.Value;
        _credentials = credentials;
        _skOptions = skOptions.Value;
        _logger = logger;
    }

    /// <summary>
    /// Requests a natural-language comparison paragraph from the router LLM.
    /// </summary>
    /// <param name="prompt">Full prompt text including comparison data.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Generated text, or null if the request failed.</returns>
    public async Task<string?> SummarizeAsync(string prompt, CancellationToken cancellationToken = default)
    {
        var token = ResolveToken();
        if (string.IsNullOrWhiteSpace(token))
        {
            return null;
        }

        var requestBody = JsonSerializer.Serialize(new
        {
            model = _skOptions.SummarizationModelId,
            messages = new[]
            {
                new { role = "user", content = prompt }
            },
            max_tokens = _skOptions.SummarizationMaxTokens,
            stream = false
        });

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(_hfOptions.RequestTimeoutSeconds));

        using var request = new HttpRequestMessage(HttpMethod.Post, _skOptions.RouterChatCompletionsUrl);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Content = new StringContent(requestBody, Encoding.UTF8, "application/json");

        try
        {
            var response = await _httpClient.SendAsync(request, timeoutCts.Token).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "Router summarization failed: HTTP {StatusCode} — {Body}",
                    (int)response.StatusCode,
                    body.Length > 300 ? body[..300] : body);
                return null;
            }

            return ParseChatCompletion(body);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Router summarization request failed.");
            return null;
        }
    }

    private string ResolveToken() => _credentials.Token;

    private static string? ParseChatCompletion(string body)
    {
        using var doc = JsonDocument.Parse(body);
        if (!doc.RootElement.TryGetProperty("choices", out var choices) ||
            choices.GetArrayLength() == 0)
        {
            return null;
        }

        var message = choices[0].GetProperty("message");
        if (message.TryGetProperty("content", out var content))
        {
            return content.GetString()?.Trim();
        }

        return null;
    }
}
