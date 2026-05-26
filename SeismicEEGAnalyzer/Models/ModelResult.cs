namespace SeismicEEGAnalyzer.Models;

/// <summary>
/// Result of a single Hugging Face EEG model inference call.
/// </summary>
/// <param name="ModelKey">Configuration key (ModelA, ModelB, or ModelC).</param>
/// <param name="ModelId">Hugging Face repository id (aspirational identity).</param>
/// <param name="DisplayName">Human-readable model name.</param>
/// <param name="Success">Whether inference completed successfully.</param>
/// <param name="PredictedLabel">Top predicted label, if parsed.</param>
/// <param name="Confidence">Confidence score for the top label, if parsed.</param>
/// <param name="LatencyMs">Round-trip latency in milliseconds.</param>
/// <param name="RawJson">Full raw JSON response body.</param>
/// <param name="ErrorMessage">Error details when <paramref name="Success"/> is false.</param>
/// <param name="ArchitectureNotes">Architecture and role notes for qualitative comparison.</param>
/// <param name="AllClassProbabilities">Map of human-readable class label to softmax probability.</param>
/// <param name="ModelStatus">Lifecycle status: Success | Fallback | Failed.</param>
/// <param name="LocalCheckpoint">Local checkpoint that actually executed (or empty in router mode).</param>
public sealed record ModelResult(
    string ModelKey,
    string ModelId,
    string DisplayName,
    bool Success,
    string? PredictedLabel,
    double? Confidence,
    long LatencyMs,
    string RawJson,
    string? ErrorMessage,
    string ArchitectureNotes,
    IReadOnlyDictionary<string, double>? AllClassProbabilities = null,
    string ModelStatus = "Failed",
    string LocalCheckpoint = "");

/// <summary>
/// Outcome of the ensemble vote across the three model predictions.
/// </summary>
/// <param name="HasResult">True when a label could be resolved.</param>
/// <param name="Label">Final ensemble label (majority vote or highest-confidence fallback).</param>
/// <param name="Method">Resolution method: "Majority vote (N/M)" or "Highest-confidence fallback".</param>
/// <param name="Confidence">Aggregated confidence (average of agreeing voters or chosen voter's confidence).</param>
/// <param name="AgreeingModels">Display names of models that agreed on the ensemble label.</param>
public sealed record EnsembleResult(
    bool HasResult,
    string? Label,
    string Method,
    double? Confidence,
    IReadOnlyList<string> AgreeingModels)
{
    public static EnsembleResult None { get; } =
        new(false, null, "No successful predictions to aggregate", null, Array.Empty<string>());
}

/// <summary>
/// Aggregated comparison metrics across all models.
/// </summary>
public sealed class ComparisonSummary
{
    /// <summary>Individual model results included in the comparison.</summary>
    public IReadOnlyList<ModelResult> Results { get; init; } = Array.Empty<ModelResult>();

    /// <summary>Model keys ordered by latency (fastest first).</summary>
    public IReadOnlyList<string> LatencyRanking { get; init; } = Array.Empty<string>();

    /// <summary>Whether all successful models agree on the top label.</summary>
    public bool AllAgree { get; init; }

    /// <summary>Details when models disagree on labels.</summary>
    public string AgreementDetails { get; init; } = string.Empty;

    /// <summary>Minimum confidence among successful models.</summary>
    public double? ConfidenceMin { get; init; }

    /// <summary>Maximum confidence among successful models.</summary>
    public double? ConfidenceMax { get; init; }

    /// <summary>Average confidence among successful models.</summary>
    public double? ConfidenceAverage { get; init; }

    /// <summary>Per-model qualitative architecture notes.</summary>
    public IReadOnlyDictionary<string, string> QualitativeNotes { get; init; } =
        new Dictionary<string, string>();

    /// <summary>Rule-based recommendation when LLM summarization is unavailable.</summary>
    public string RuleBasedRecommendation { get; init; } = string.Empty;

    /// <summary>Natural-language comparison paragraph (from SK or fallback).</summary>
    public string ComparisonParagraph { get; set; } = string.Empty;

    /// <summary>Resolved ensemble vote across successful models.</summary>
    public EnsembleResult Ensemble { get; set; } = EnsembleResult.None;

    /// <summary>Sum of per-model latencies (estimate of a sequential run).</summary>
    public long SequentialEstimateMs { get; set; }

    /// <summary>Wall-clock duration of the parallel Task.WhenAll invocation.</summary>
    public long ParallelActualMs { get; set; }

    /// <summary>Milliseconds saved by running in parallel vs sequential estimate.</summary>
    public long ParallelSavingsMs => Math.Max(0, SequentialEstimateMs - ParallelActualMs);

    /// <summary>Approximate speedup factor (sequential / parallel).</summary>
    public double ParallelSpeedup =>
        ParallelActualMs > 0 ? (double)SequentialEstimateMs / ParallelActualMs : 0.0;
}

/// <summary>
/// Metadata describing the EEG input used for inference.
/// </summary>
public sealed class EegInputMetadata
{
    /// <summary>Number of channels in the input matrix.</summary>
    public int ChannelCount { get; init; }

    /// <summary>Samples per channel.</summary>
    public int SamplesPerChannel { get; init; }

    /// <summary>Sampling rate in Hz.</summary>
    public int SampleRateHz { get; init; }

    /// <summary>Signal duration in seconds.</summary>
    public double DurationSeconds { get; init; }

    /// <summary>Human-readable input description.</summary>
    public string Description { get; init; } = string.Empty;

    /// <summary>JSON-serialized input payload.</summary>
    public string InputJson { get; init; } = string.Empty;
}
