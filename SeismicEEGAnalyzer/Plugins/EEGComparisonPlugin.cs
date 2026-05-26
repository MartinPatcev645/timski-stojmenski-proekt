using System.ComponentModel;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel;
using SeismicEEGAnalyzer.Configuration;
using SeismicEEGAnalyzer.Models;
using SeismicEEGAnalyzer.Services;

namespace SeismicEEGAnalyzer.Plugins;

/// <summary>
/// Semantic Kernel plugin exposing three EEG model inference functions.
/// </summary>
public sealed class EEGComparisonPlugin
{
    private readonly IEEGInferenceService _inferenceService;
    private readonly ModelsOptions _modelsOptions;
    private readonly ILogger<EEGComparisonPlugin> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="EEGComparisonPlugin"/> class.
    /// </summary>
    public EEGComparisonPlugin(
        IEEGInferenceService inferenceService,
        Microsoft.Extensions.Options.IOptions<ModelsOptions> modelsOptions,
        ILogger<EEGComparisonPlugin> logger)
    {
        _inferenceService = inferenceService;
        _modelsOptions = modelsOptions.Value;
        _logger = logger;
    }

    /// <summary>
    /// Runs the EEGFormer transformer (locally backed by BIOT-PREST-16ch when EEGFormer is
    /// unavailable on serverless hf-inference).
    /// </summary>
    /// <param name="inputJson">JSON-serialized float[][] channel data.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    [KernelFunction("RunEEGFormer")]
    [Description("Runs EEGFormer transformer feature extraction on EEG input JSON (local backend: BIOT-PREST-16ch).")]
    public Task<ModelResult> RunEEGFormerAsync(
        string inputJson,
        CancellationToken cancellationToken = default) =>
        RunModelInternalAsync("ModelA", inputJson, cancellationToken);

    /// <summary>
    /// Runs the UniMSE-EEG unified multimodal encoder (locally backed by CodeBrain-pretrained).
    /// </summary>
    /// <param name="inputJson">JSON-serialized float[][] channel data.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    [KernelFunction("RunUniMSEEEG")]
    [Description("Runs UniMSE-EEG zero-shot classification on EEG input JSON (local backend: CodeBrain-pretrained).")]
    public Task<ModelResult> RunUniMSEEEGAsync(
        string inputJson,
        CancellationToken cancellationToken = default) =>
        RunModelInternalAsync("ModelB", inputJson, cancellationToken);

    /// <summary>
    /// Runs the EEGNetv4 compact CNN motor-imagery classifier
    /// (locally backed by PierreGtch/EEGNetv4 BNCI2014001 variant).
    /// </summary>
    /// <param name="inputJson">JSON-serialized float[][] channel data.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    [KernelFunction("RunEEGNetv4")]
    [Description("Runs EEGNetv4 4-class motor-imagery classification on EEG input JSON (local backend: PierreGtch/EEGNetv4 BNCI2014001).")]
    public Task<ModelResult> RunEEGNetv4Async(
        string inputJson,
        CancellationToken cancellationToken = default) =>
        RunModelInternalAsync("ModelC", inputJson, cancellationToken);

    private async Task<ModelResult> RunModelInternalAsync(
        string modelKey,
        string inputJson,
        CancellationToken cancellationToken)
    {
        var definition = _modelsOptions.GetByKey(modelKey);
        var architectureNotes = $"{definition.Architecture} — {definition.Role}";

        try
        {
            var channelData = JsonSerializer.Deserialize<float[][]>(inputJson)
                ?? throw new JsonException("Deserialized channel data is null.");

            return await _inferenceService
                .RunInferenceAsync(modelKey, channelData, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Plugin failed for {ModelKey}", modelKey);
            return new ModelResult(
                ModelKey: modelKey,
                ModelId: definition.Id,
                DisplayName: definition.DisplayName,
                Success: false,
                PredictedLabel: null,
                Confidence: null,
                LatencyMs: 0,
                RawJson: string.Empty,
                ErrorMessage: $"{definition.DisplayName}: {ex.Message}",
                ArchitectureNotes: architectureNotes,
                AllClassProbabilities: null,
                ModelStatus: "Failed",
                LocalCheckpoint: definition.LocalCheckpoint);
        }
    }
}
