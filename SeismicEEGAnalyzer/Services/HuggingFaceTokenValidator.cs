using System.Net.Http.Headers;
using System.Text.Json;

namespace SeismicEEGAnalyzer.Services;

/// <summary>
/// Validates Hugging Face API tokens against the Hub API.
/// </summary>
public static class HuggingFaceTokenValidator
{
    private static readonly string[] PlaceholderTokens =
    [
        "hf_PLACEHOLDER",
        "hf_your_token_here",
        "hf_your_real_token",
        "hf_xxxxxxxx",
        "hf_xxx"
    ];

    /// <summary>
    /// Returns true if the token has the expected format and is not a known placeholder.
    /// </summary>
    /// <param name="token">Token to check.</param>
    /// <returns>Whether the token passes local format validation.</returns>
    public static bool IsPlausibleFormat(string? token)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return false;
        }

        var trimmed = token.Trim();
        if (!trimmed.StartsWith("hf_", StringComparison.Ordinal))
        {
            return false;
        }

        if (trimmed.Length < 20)
        {
            return false;
        }

        return !PlaceholderTokens.Any(p =>
            trimmed.Equals(p, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Verifies the token with the Hugging Face whoami API.
    /// </summary>
    /// <param name="token">Bearer token.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Hub username when valid.</returns>
    public static async Task<string> ValidateWithHubAsync(
        string token,
        CancellationToken cancellationToken = default)
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            "https://huggingface.co/api/whoami-v2");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            throw new InvalidOperationException(
                "Hugging Face token was rejected (401). Create a new token at " +
                "https://huggingface.co/settings/tokens with at least READ permission " +
                "and Inference Providers access, then set HF_TOKEN or HuggingFace:Token.");
        }

        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(
                $"Could not validate Hugging Face token: HTTP {(int)response.StatusCode}. {body}");
        }

        using var doc = JsonDocument.Parse(body);
        if (doc.RootElement.TryGetProperty("name", out var nameProp))
        {
            return nameProp.GetString() ?? "unknown";
        }

        return "unknown";
    }
}
