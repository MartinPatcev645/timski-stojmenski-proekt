using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SeismicEEGAnalyzer.Configuration;
using SeismicEEGAnalyzer.Models;

namespace SeismicEEGAnalyzer.Services;

/// <summary>
/// Calls the Hugging Face Inference API for EEG models with retry and response parsing.
/// </summary>
public sealed class HuggingFaceEEGService : IEEGInferenceService
{
    private readonly HttpClient _httpClient;
    private readonly HuggingFaceOptions _hfOptions;
    private readonly ResolvedHuggingFaceCredentials _credentials;
    private readonly ModelsOptions _modelsOptions;
    private readonly ILogger<HuggingFaceEEGService> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="HuggingFaceEEGService"/> class.
    /// </summary>
    public HuggingFaceEEGService(
        HttpClient httpClient,
        IOptions<HuggingFaceOptions> hfOptions,
        ResolvedHuggingFaceCredentials credentials,
        IOptions<ModelsOptions> modelsOptions,
        ILogger<HuggingFaceEEGService> logger)
    {
        _httpClient = httpClient;
        _hfOptions = hfOptions.Value;
        _credentials = credentials;
        _modelsOptions = modelsOptions.Value;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<ModelResult> RunInferenceAsync(
        string modelKey,
        float[][] channelData,
        CancellationToken cancellationToken = default)
    {
        var definition = _modelsOptions.GetByKey(modelKey);
        var architectureNotes = $"{definition.Architecture} — {definition.Role}";

        try
        {
            var payload = JsonSerializer.Serialize(new { inputs = channelData });
            var url = $"{_hfOptions.InferenceBaseUrl.TrimEnd('/')}/{definition.Id}";

            var stopwatch = Stopwatch.StartNew();
            var (statusCode, body) = await SendWithRetryAsync(url, payload, definition.Id, cancellationToken)
                .ConfigureAwait(false);
            stopwatch.Stop();

            if (!IsSuccessStatus(statusCode))
            {
                var error = FormatHttpError(statusCode, body);
                return CreateFailedResult(
                    modelKey,
                    definition,
                    architectureNotes,
                    stopwatch.ElapsedMilliseconds,
                    body,
                    error);
            }

            var (label, confidence) = ParseResponse(body);
            return new ModelResult(
                ModelKey: modelKey,
                ModelId: definition.Id,
                DisplayName: definition.DisplayName,
                Success: true,
                PredictedLabel: label,
                Confidence: confidence,
                LatencyMs: stopwatch.ElapsedMilliseconds,
                RawJson: body,
                ErrorMessage: null,
                ArchitectureNotes: architectureNotes,
                AllClassProbabilities: null,
                ModelStatus: "Success",
                LocalCheckpoint: string.Empty);
        }
        catch (OperationCanceledException)
        {
            return CreateFailedResult(
                modelKey,
                definition,
                architectureNotes,
                0,
                string.Empty,
                $"{definition.DisplayName}: Request timed out after {_hfOptions.RequestTimeoutSeconds} seconds.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Inference failed for model {ModelId}", definition.Id);
            return CreateFailedResult(
                modelKey,
                definition,
                architectureNotes,
                0,
                string.Empty,
                $"{definition.DisplayName}: {ex.Message}");
        }
    }

    private async Task<(HttpStatusCode StatusCode, string Body)> SendWithRetryAsync(
        string url,
        string payload,
        string modelId,
        CancellationToken cancellationToken)
    {
        var maxAttempts = _hfOptions.MaxRetries + 1;

        for (var attempt = 0; attempt < maxAttempts; attempt++)
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(_hfOptions.RequestTimeoutSeconds));

            using var request = new HttpRequestMessage(HttpMethod.Post, url);
            request.Headers.Authorization =
                new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", ResolveToken());
            request.Content = new StringContent(payload, Encoding.UTF8, "application/json");

            var response = await _httpClient.SendAsync(request, timeoutCts.Token).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);

            if (ShouldRetry(response.StatusCode, body) && attempt < maxAttempts - 1)
            {
                var delay = _hfOptions.RetryBaseDelayMs * (int)Math.Pow(2, attempt);
                _logger.LogWarning(
                    "Model {ModelId} is loading (attempt {Attempt}/{Max}). Retrying in {Delay}ms.",
                    modelId,
                    attempt + 1,
                    maxAttempts,
                    delay);
                await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
                continue;
            }

            return (response.StatusCode, body);
        }

        return (HttpStatusCode.ServiceUnavailable, "{\"error\":\"Model is loading\"}");
    }

    private static bool ShouldRetry(HttpStatusCode statusCode, string body)
    {
        if (statusCode == HttpStatusCode.ServiceUnavailable)
        {
            return true;
        }

        if (string.IsNullOrWhiteSpace(body))
        {
            return false;
        }

        return body.Contains("loading", StringComparison.OrdinalIgnoreCase)
               || body.Contains("Model is loading", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsSuccessStatus(HttpStatusCode statusCode) =>
        (int)statusCode >= 200 && (int)statusCode < 300;

    private string ResolveToken() => _credentials.Token;

    private static string FormatHttpError(HttpStatusCode statusCode, string body)
    {
        var message = ExtractErrorMessage(body);
        if (statusCode == HttpStatusCode.Unauthorized)
        {
            return $"HTTP 401: {message}. Verify HF_TOKEN is a valid Hugging Face token with READ and Inference Providers permissions.";
        }

        return $"HTTP {(int)statusCode}: {message}";
    }

    private static ModelResult CreateFailedResult(
        string modelKey,
        ModelDefinition definition,
        string architectureNotes,
        long latencyMs,
        string rawJson,
        string errorMessage) =>
        new(
            ModelKey: modelKey,
            ModelId: definition.Id,
            DisplayName: definition.DisplayName,
            Success: false,
            PredictedLabel: null,
            Confidence: null,
            LatencyMs: latencyMs,
            RawJson: rawJson,
            ErrorMessage: errorMessage,
            ArchitectureNotes: architectureNotes,
            AllClassProbabilities: null,
            ModelStatus: "Failed",
            LocalCheckpoint: string.Empty);

    private static string ExtractErrorMessage(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("error", out var errorProp))
            {
                return errorProp.GetString() ?? body;
            }
        }
        catch (JsonException)
        {
            // Fall through to raw body.
        }

        return body.Length > 200 ? body[..200] : body;
    }

    /// <summary>
    /// Parses heterogeneous Hugging Face responses into a label and confidence.
    /// </summary>
    internal static (string? Label, double? Confidence) ParseResponse(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return (null, null);
        }

        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;

            if (root.ValueKind == JsonValueKind.Object)
            {
                if (root.TryGetProperty("error", out _))
                {
                    return (null, null);
                }

                if (root.TryGetProperty("label", out var singleLabel) &&
                    root.TryGetProperty("score", out var singleScore))
                {
                    return (singleLabel.GetString(), singleScore.GetDouble());
                }
            }

            if (root.ValueKind == JsonValueKind.Array && root.GetArrayLength() > 0)
            {
                var first = root[0];
                if (first.ValueKind == JsonValueKind.Object &&
                    first.TryGetProperty("label", out var labelProp) &&
                    first.TryGetProperty("score", out var scoreProp))
                {
                    return (labelProp.GetString(), scoreProp.GetDouble());
                }

                if (first.ValueKind == JsonValueKind.Array || first.ValueKind == JsonValueKind.Number)
                {
                    return ParseEmbeddingArray(root);
                }
            }
        }
        catch (JsonException)
        {
            return ("unparsed_response", null);
        }

        return ("unparsed_response", null);
    }

    private static (string? Label, double? Confidence) ParseEmbeddingArray(JsonElement root)
    {
        var flatValues = new List<double>();
        CollectNumericValues(root, flatValues, maxCount: 512);

        if (flatValues.Count == 0)
        {
            return ("embedding_empty", null);
        }

        var max = flatValues.Max();
        var min = flatValues.Min();
        var avg = flatValues.Average();
        var confidence = max > 0 ? (max - min) / (max + 1e-6) : avg;

        return ($"embedding_dim_{flatValues.Count}", Math.Clamp(confidence, 0, 1));
    }

    private static void CollectNumericValues(JsonElement element, List<double> values, int maxCount)
    {
        if (values.Count >= maxCount)
        {
            return;
        }

        switch (element.ValueKind)
        {
            case JsonValueKind.Number:
                values.Add(element.GetDouble());
                break;
            case JsonValueKind.Array:
                foreach (var child in element.EnumerateArray())
                {
                    CollectNumericValues(child, values, maxCount);
                    if (values.Count >= maxCount)
                    {
                        return;
                    }
                }
                break;
        }
    }
}
