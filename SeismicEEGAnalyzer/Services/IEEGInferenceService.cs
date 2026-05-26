using SeismicEEGAnalyzer.Models;

namespace SeismicEEGAnalyzer.Services;

/// <summary>
/// Abstraction for running EEG inference against Hugging Face models.
/// </summary>
public interface IEEGInferenceService
{
    /// <summary>
    /// Runs inference for the specified model key against channel data.
    /// </summary>
    /// <param name="modelKey">Configuration key (ModelA, ModelB, or ModelC).</param>
    /// <param name="channelData">EEG data as channels × time samples.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Structured inference result.</returns>
    Task<ModelResult> RunInferenceAsync(
        string modelKey,
        float[][] channelData,
        CancellationToken cancellationToken = default);
}
