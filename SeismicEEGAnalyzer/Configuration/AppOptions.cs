namespace SeismicEEGAnalyzer.Configuration;

/// <summary>
/// How EEG models are invoked: serverless Hugging Face router or local Python.
/// </summary>
public sealed class InferenceOptions
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "Inference";

    /// <summary>
    /// <c>HuggingFaceRouter</c> (default) or <c>Local</c> for braindecode Python scripts.
    /// </summary>
    public string Mode { get; set; } = "Local";

    /// <summary>Path to python.exe; empty auto-detects local-eeg-inference/.venv.</summary>
    public string PythonExecutable { get; set; } = string.Empty;

    /// <summary>Path to run_inference.py relative to app base directory; empty uses repo default.</summary>
    public string ScriptPath { get; set; } = string.Empty;

    /// <summary>Max seconds per local model invocation (weights may download on first run).</summary>
    public int TimeoutSeconds { get; set; } = 600;
}

/// <summary>
/// Local Python inference settings (alias section for script paths).
/// </summary>
public sealed class LocalInferenceOptions
{
    /// <summary>Configuration section name (same as <see cref="InferenceOptions"/>).</summary>
    public const string SectionName = InferenceOptions.SectionName;

    public string PythonExecutable { get; set; } = string.Empty;

    public string ScriptPath { get; set; } = string.Empty;

    public int TimeoutSeconds { get; set; } = 600;
}

/// <summary>
/// Hugging Face API and inference configuration.
/// </summary>
public sealed class HuggingFaceOptions
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "HuggingFace";

    /// <summary>API bearer token (overridden by HF_TOKEN environment variable).</summary>
    public string Token { get; set; } = string.Empty;

    /// <summary>Base URL for the Inference API (without trailing model id).</summary>
    public string InferenceBaseUrl { get; set; } = string.Empty;

    /// <summary>Per-request timeout in seconds.</summary>
    public int RequestTimeoutSeconds { get; set; } = 30;

    /// <summary>Maximum retry attempts for model-loading (503) responses.</summary>
    public int MaxRetries { get; set; } = 3;

    /// <summary>Base delay in milliseconds for exponential backoff.</summary>
    public int RetryBaseDelayMs { get; set; } = 2000;
}

/// <summary>
/// Metadata for a single Hugging Face EEG model.
/// </summary>
public sealed class ModelDefinition
{
    /// <summary>Hugging Face model repository id (aspirational identity).</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Human-readable display name.</summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>Architecture description for reports.</summary>
    public string Architecture { get; set; } = string.Empty;

    /// <summary>Role description for reports.</summary>
    public string Role { get; set; } = string.Empty;

    /// <summary>Hugging Face pipeline task type.</summary>
    public string Task { get; set; } = string.Empty;

    /// <summary>Public model card URL.</summary>
    public string HubUrl { get; set; } = string.Empty;

    /// <summary>
    /// Local checkpoint that actually runs in <c>Local</c> inference mode.
    /// Honest disclosure when the aspirational <see cref="Id"/> is unavailable on hf-inference.
    /// </summary>
    public string LocalCheckpoint { get; set; } = string.Empty;

    /// <summary>
    /// Ordered class labels for index → human-readable mapping.
    /// Indices align with the model's softmax output positions.
    /// </summary>
    public string[] ClassLabels { get; set; } = Array.Empty<string>();

    /// <summary>
    /// Native training task / class semantics (e.g. "4-class motor imagery (BNCI2014001)" or
    /// "binary pretraining proxy — not natively MI"). Documented in the report.
    /// </summary>
    public string NativeTask { get; set; } = string.Empty;

    /// <summary>Approximate parameter count (e.g. "~3K", "~80M") for architecture comparison.</summary>
    public string Parameters { get; set; } = string.Empty;

    /// <summary>Training dataset description for architecture comparison table.</summary>
    public string TrainingDataset { get; set; } = string.Empty;

    /// <summary>Intended clinical / downstream task for architecture comparison table.</summary>
    public string ClinicalTask { get; set; } = string.Empty;
}

/// <summary>
/// Configuration for all three EEG models.
/// </summary>
public sealed class ModelsOptions
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "Models";

    /// <summary>Model A — EEGFormer.</summary>
    public ModelDefinition ModelA { get; set; } = new();

    /// <summary>Model B — UniMSE-EEG.</summary>
    public ModelDefinition ModelB { get; set; } = new();

    /// <summary>Model C — EEGNetv4.</summary>
    public ModelDefinition ModelC { get; set; } = new();

    /// <summary>
    /// Resolves a model definition by configuration key.
    /// </summary>
    /// <param name="modelKey">One of ModelA, ModelB, or ModelC.</param>
    /// <returns>The matching model definition.</returns>
    /// <exception cref="ArgumentException">Thrown when the key is unknown.</exception>
    public ModelDefinition GetByKey(string modelKey) => modelKey switch
    {
        "ModelA" => ModelA,
        "ModelB" => ModelB,
        "ModelC" => ModelC,
        _ => throw new ArgumentException($"Unknown model key: {modelKey}", nameof(modelKey))
    };
}

/// <summary>
/// Synthetic or configured EEG input parameters.
/// </summary>
public sealed class EegInputOptions
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "EegInput";

    /// <summary>Number of EEG channels.</summary>
    public int ChannelCount { get; set; } = 22;

    /// <summary>Time samples per channel.</summary>
    public int SamplesPerChannel { get; set; } = 1000;

    /// <summary>Sampling rate in Hz.</summary>
    public int SampleRateHz { get; set; } = 250;

    /// <summary>Description shown in the PDF report.</summary>
    public string Description { get; set; } = string.Empty;
}

/// <summary>
/// Semantic Kernel summarization settings.
/// </summary>
public sealed class SemanticKernelOptions
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "SemanticKernel";

    /// <summary>OpenAI-compatible chat completions URL on the HF router.</summary>
    public string RouterChatCompletionsUrl { get; set; } = string.Empty;

    /// <summary>Hugging Face text-generation model id for comparison summary.</summary>
    public string SummarizationModelId { get; set; } = string.Empty;

    /// <summary>Maximum tokens for summarization output.</summary>
    public int SummarizationMaxTokens { get; set; } = 512;

    /// <summary>Prompt template with {{$input}} placeholder.</summary>
    public string SummarizationPromptTemplate { get; set; } = string.Empty;
}

/// <summary>
/// Output directory configuration.
/// </summary>
public sealed class OutputOptions
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "Output";

    /// <summary>Directory where PDF reports are written.</summary>
    public string Directory { get; set; } = "./output";
}

/// <summary>
/// PDF report formatting options.
/// </summary>
public sealed class ReportingOptions
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "Reporting";

    /// <summary>Maximum characters of raw model output in the results section.</summary>
    public int RawOutputTruncateLength { get; set; } = 300;

    /// <summary>Application name displayed in the report header.</summary>
    public string ApplicationName { get; set; } = "SeismicEEGAnalyzer";

    /// <summary>Cover page report title.</summary>
    public string ReportTitle { get; set; } =
        "EEG Foundational Model Comparison Report";

    /// <summary>Subtitle on the cover page.</summary>
    public string ReportSubtitle { get; set; } =
        "Three Hugging Face models evaluated via Semantic Kernel orchestration";

    /// <summary>Footer confidentiality note.</summary>
    public string ConfidentialityNote { get; set; } =
        "Internal technical use — do not distribute without approval";

    /// <summary>Maximum characters of input JSON shown in the PDF appendix.</summary>
    public int AppendixInputPreviewMaxLength { get; set; } = 800;

    /// <summary>Author or team listed on the cover page.</summary>
    public string Author { get; set; } = string.Empty;

    /// <summary>Institution / organization listed on the cover page.</summary>
    public string Institution { get; set; } = string.Empty;

    /// <summary>Report version string overriding the assembly version.</summary>
    public string Version { get; set; } = string.Empty;
}
