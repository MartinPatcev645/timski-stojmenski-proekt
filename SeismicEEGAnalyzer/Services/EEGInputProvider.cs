using System.Text.Json;
using Microsoft.Extensions.Options;
using SeismicEEGAnalyzer.Configuration;
using SeismicEEGAnalyzer.Models;

namespace SeismicEEGAnalyzer.Services;

/// <summary>
/// Generates a deterministic synthetic motor-imagery EEG signal and serializes it for inference plugins.
///
/// Signal model (right-hand motor imagery surrogate, 22-channel 10-20 montage approximation):
///   * Baseline Gaussian noise sigma ~ 5 (z-score arbitrary units) on all channels.
///   * Mu rhythm (10 Hz, amplitude 20) on all channels with event-related desynchronization (ERD)
///     on C3 (contralateral to right-hand movement) after t = 2.0 s.
///   * Beta rhythm (20 Hz, amplitude 10) with mild ERS on C4 (ipsilateral) during the same window.
///   * Light cross-channel cosine coupling so the signal is not channel-independent.
///
/// Deterministic random seed (42) so runs are reproducible.
/// </summary>
public sealed class EEGInputProvider
{
    private const int RandomSeed = 42;

    // Approximate 10-20 motor cortex channel indices in a typical 22-channel BCI montage.
    private const int C3ChannelIndex = 7;
    private const int CzChannelIndex = 11;
    private const int C4ChannelIndex = 12;

    private const double BaselineNoiseSigma = 5.0;
    private const double MuFrequencyHz = 10.0;
    private const double MuAmplitude = 20.0;
    private const double BetaFrequencyHz = 20.0;
    private const double BetaAmplitude = 10.0;

    // Event-related desync/sync window
    private const double ErdOnsetSeconds = 2.0;
    private const double ErdContralateralAttenuation = 0.45; // C3 keeps ~45% of mu amplitude during MI
    private const double ErsIpsilateralGain = 1.30;          // C4 beta boosted ~30% during MI

    private readonly EegInputOptions _options;

    public EEGInputProvider(IOptions<EegInputOptions> options)
    {
        _options = options.Value;
    }

    /// <summary>
    /// Builds the reproducible synthetic motor-imagery EEG matrix (channels x samples).
    /// </summary>
    public float[][] GenerateChannelData()
    {
        var channels = _options.ChannelCount;
        var samples = _options.SamplesPerChannel;
        var fs = _options.SampleRateHz > 0 ? _options.SampleRateHz : 250;
        var rng = new Random(RandomSeed);

        var data = new float[channels][];
        for (var c = 0; c < channels; c++)
        {
            data[c] = new float[samples];
            var channelPhase = c * 0.27;

            for (var t = 0; t < samples; t++)
            {
                var seconds = (double)t / fs;
                var inMiWindow = seconds >= ErdOnsetSeconds;

                var noise = SampleGaussian(rng) * BaselineNoiseSigma;

                var muAmplitude = MuAmplitude;
                if (c == C3ChannelIndex && inMiWindow)
                {
                    muAmplitude *= ErdContralateralAttenuation;
                }
                else if (c == CzChannelIndex && inMiWindow)
                {
                    muAmplitude *= 0.75;
                }
                var mu = muAmplitude *
                         Math.Sin(2.0 * Math.PI * MuFrequencyHz * seconds + channelPhase);

                var betaAmplitude = BetaAmplitude;
                if (c == C4ChannelIndex && inMiWindow)
                {
                    betaAmplitude *= ErsIpsilateralGain;
                }
                else if (c == C3ChannelIndex && inMiWindow)
                {
                    betaAmplitude *= 0.7;
                }
                var beta = betaAmplitude *
                           Math.Sin(2.0 * Math.PI * BetaFrequencyHz * seconds + channelPhase * 1.7);

                var coupling = 1.5 * Math.Cos((c + 1) * 0.11 + seconds * 0.4);

                data[c][t] = (float)(mu + beta + coupling + noise);
            }
        }

        return data;
    }

    /// <summary>
    /// Box-Muller transform sampling a standard Gaussian variate.
    /// </summary>
    private static double SampleGaussian(Random rng)
    {
        var u1 = 1.0 - rng.NextDouble();
        var u2 = 1.0 - rng.NextDouble();
        return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
    }

    /// <summary>
    /// Serializes channel data to JSON for KernelFunction input.
    /// </summary>
    public string SerializeToJson(float[][] channelData) =>
        JsonSerializer.Serialize(channelData);

    /// <summary>
    /// Creates metadata describing the current input configuration.
    /// </summary>
    public EegInputMetadata CreateMetadata(float[][] channelData)
    {
        var duration = _options.SampleRateHz > 0
            ? (double)_options.SamplesPerChannel / _options.SampleRateHz
            : 0;

        return new EegInputMetadata
        {
            ChannelCount = channelData.Length,
            SamplesPerChannel = channelData.Length > 0 ? channelData[0].Length : 0,
            SampleRateHz = _options.SampleRateHz,
            DurationSeconds = duration,
            Description = _options.Description,
            InputJson = SerializeToJson(channelData)
        };
    }
}
