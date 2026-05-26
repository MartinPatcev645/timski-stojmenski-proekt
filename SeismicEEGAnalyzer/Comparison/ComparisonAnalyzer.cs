using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SeismicEEGAnalyzer.Configuration;
using SeismicEEGAnalyzer.Models;

namespace SeismicEEGAnalyzer.Comparison;

/// <summary>
/// Computes latency ranking, label agreement, confidence spread, and rule-based recommendations.
/// </summary>
public sealed class ComparisonAnalyzer
{
    private readonly ModelsOptions _modelsOptions;
    private readonly ILogger<ComparisonAnalyzer> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ComparisonAnalyzer"/> class.
    /// </summary>
    public ComparisonAnalyzer(
        IOptions<ModelsOptions> modelsOptions,
        ILogger<ComparisonAnalyzer> logger)
    {
        _modelsOptions = modelsOptions.Value;
        _logger = logger;
    }

    /// <summary>
    /// Analyzes model results and produces a structured comparison summary.
    /// </summary>
    /// <param name="results">Results from all three models.</param>
    /// <param name="parallelWallClock">Optional wall-clock duration of the parallel Task.WhenAll call.</param>
    /// <returns>Aggregated comparison metrics.</returns>
    public ComparisonSummary Analyze(
        IReadOnlyList<ModelResult> results,
        TimeSpan? parallelWallClock = null)
    {
        var successful = results.Where(r => r.Success).ToList();
        var latencyRanking = BuildLatencyRanking(results);
        var (allAgree, agreementDetails) = ComputeAgreement(successful);
        var (min, max, avg) = ComputeConfidenceSpread(successful);
        var qualitativeNotes = BuildQualitativeNotes();
        var ensemble = ResolveEnsemble(successful);
        var recommendation = BuildRuleBasedRecommendation(successful, ensemble);

        var sequentialEstimateMs = results.Sum(r => r.LatencyMs);
        var parallelActualMs = parallelWallClock.HasValue
            ? (long)parallelWallClock.Value.TotalMilliseconds
            : (results.Count > 0 ? results.Max(r => r.LatencyMs) : 0L);

        var summary = new ComparisonSummary
        {
            Results = results,
            LatencyRanking = latencyRanking,
            AllAgree = allAgree,
            AgreementDetails = agreementDetails,
            ConfidenceMin = min,
            ConfidenceMax = max,
            ConfidenceAverage = avg,
            QualitativeNotes = qualitativeNotes,
            RuleBasedRecommendation = recommendation,
            Ensemble = ensemble,
            SequentialEstimateMs = sequentialEstimateMs,
            ParallelActualMs = parallelActualMs,
            ComparisonParagraph = BuildFallbackParagraph(
                results,
                latencyRanking,
                allAgree,
                agreementDetails,
                min,
                max,
                avg,
                recommendation,
                ensemble,
                sequentialEstimateMs,
                parallelActualMs)
        };

        _logger.LogInformation(
            "Comparison: LatencyRanking={Ranking}, AllAgree={Agree}, ConfidenceMin={Min}, ConfidenceMax={Max}, ConfidenceAvg={Avg}, Ensemble={EnsembleLabel} ({EnsembleMethod}), Sequential={SeqMs}ms, Parallel={ParMs}ms",
            string.Join(" > ", latencyRanking),
            allAgree,
            min,
            max,
            avg,
            ensemble.Label ?? "N/A",
            ensemble.Method,
            sequentialEstimateMs,
            parallelActualMs);

        return summary;
    }

    private static EnsembleResult ResolveEnsemble(IReadOnlyList<ModelResult> successful)
    {
        var labeled = successful
            .Where(r => !string.IsNullOrWhiteSpace(r.PredictedLabel))
            .ToList();
        if (labeled.Count == 0)
        {
            return EnsembleResult.None;
        }

        var groups = labeled
            .GroupBy(r => r.PredictedLabel!.Trim(), StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Count())
            .ThenByDescending(g => g.Average(r => r.Confidence ?? 0))
            .ToList();

        var top = groups[0];
        if (top.Count() >= 2)
        {
            var members = top.ToList();
            var avgConfidence = members.Where(m => m.Confidence.HasValue)
                .Select(m => m.Confidence!.Value)
                .DefaultIfEmpty(0.0)
                .Average();
            return new EnsembleResult(
                HasResult: true,
                Label: top.Key,
                Method: $"Majority vote ({members.Count}/{successful.Count})",
                Confidence: avgConfidence > 0 ? avgConfidence : null,
                AgreeingModels: members.Select(m => m.DisplayName).ToList());
        }

        var best = labeled
            .OrderByDescending(r => r.Confidence ?? 0)
            .ThenBy(r => r.LatencyMs)
            .First();
        return new EnsembleResult(
            HasResult: true,
            Label: best.PredictedLabel,
            Method: "Highest-confidence fallback (all models disagreed)",
            Confidence: best.Confidence,
            AgreeingModels: new[] { best.DisplayName });
    }

    private static IReadOnlyList<string> BuildLatencyRanking(IReadOnlyList<ModelResult> results)
    {
        var successful = results
            .Where(r => r.Success)
            .OrderBy(r => r.LatencyMs)
            .Select(r => r.DisplayName)
            .ToList();

        var failed = results
            .Where(r => !r.Success)
            .Select(r => $"{r.DisplayName} (FAILED)")
            .ToList();

        return successful.Concat(failed).ToList();
    }

    private static (bool AllAgree, string Details) ComputeAgreement(IReadOnlyList<ModelResult> successful)
    {
        var labels = successful
            .Where(r => !string.IsNullOrWhiteSpace(r.PredictedLabel))
            .Select(r => r.PredictedLabel!.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (labels.Count <= 1)
        {
            return (true, labels.Count == 0
                ? "No successful predictions to compare."
                : $"All models agree on label: {labels[0]}");
        }

        var details = new StringBuilder("Models disagree: ");
        foreach (var result in successful)
        {
            details.Append($"{result.DisplayName}={result.PredictedLabel ?? "N/A"}; ");
        }

        return (false, details.ToString().Trim());
    }

    private static (double? Min, double? Max, double? Avg) ComputeConfidenceSpread(
        IReadOnlyList<ModelResult> successful)
    {
        var values = successful
            .Where(r => r.Confidence.HasValue)
            .Select(r => r.Confidence!.Value)
            .ToList();

        if (values.Count == 0)
        {
            return (null, null, null);
        }

        return (values.Min(), values.Max(), values.Average());
    }

    private Dictionary<string, string> BuildQualitativeNotes()
    {
        return new Dictionary<string, string>
        {
            [_modelsOptions.ModelA.DisplayName] =
                $"{_modelsOptions.ModelA.Architecture} — {_modelsOptions.ModelA.Role}",
            [_modelsOptions.ModelB.DisplayName] =
                $"{_modelsOptions.ModelB.Architecture} — {_modelsOptions.ModelB.Role}",
            [_modelsOptions.ModelC.DisplayName] =
                $"{_modelsOptions.ModelC.Architecture} — {_modelsOptions.ModelC.Role}"
        };
    }

    private static string BuildRuleBasedRecommendation(
        IReadOnlyList<ModelResult> successful,
        EnsembleResult ensemble)
    {
        if (successful.Count == 0)
        {
            return "No model completed successfully; review API token, model availability, and input format.";
        }

        var best = successful
            .OrderByDescending(r => r.Confidence ?? 0)
            .ThenBy(r => r.LatencyMs)
            .First();

        var baseRec = $"Recommended single model: {best.DisplayName} " +
                      $"(label: {best.PredictedLabel ?? "N/A"}, confidence: {best.Confidence?.ToString("F4") ?? "N/A"}, " +
                      $"latency: {best.LatencyMs} ms).";

        if (!ensemble.HasResult)
        {
            return baseRec;
        }

        return $"Ensemble final answer: {ensemble.Label} — {ensemble.Method}. {baseRec}";
    }

    private static string BuildFallbackParagraph(
        IReadOnlyList<ModelResult> results,
        IReadOnlyList<string> latencyRanking,
        bool allAgree,
        string agreementDetails,
        double? confMin,
        double? confMax,
        double? confAvg,
        string recommendation,
        EnsembleResult ensemble,
        long sequentialMs,
        long parallelMs)
    {
        var successful = results.Where(r => r.Success).ToList();
        var sb = new StringBuilder();
        sb.Append("Three Hugging Face EEG models were invoked in parallel via Semantic Kernel. ");
        sb.Append($"Latency ranking (fastest to slowest): {string.Join(", ", latencyRanking)}. ");

        if (parallelMs > 0 && sequentialMs > parallelMs)
        {
            var savings = (sequentialMs - parallelMs) / 1000.0;
            var speedup = sequentialMs / (double)parallelMs;
            sb.Append(
                $"Parallel execution saved {savings:F2} s versus a sequential run estimate " +
                $"({sequentialMs / 1000.0:F2} s → {parallelMs / 1000.0:F2} s, {speedup:F2}× speedup). ");
        }

        if (successful.Count == 0)
        {
            sb.Append("No model returned a successful inference response in this run. ");
            foreach (var result in results.Where(r => !r.Success))
            {
                sb.Append($"{result.DisplayName} failed ({result.ErrorMessage ?? "unknown error"}). ");
            }
        }
        else
        {
            sb.Append(allAgree
                ? "All successful models agreed on the top predicted label. "
                : $"Models did not fully agree. {agreementDetails} ");

            if (confMin.HasValue && confMax.HasValue && confAvg.HasValue)
            {
                sb.Append($"Confidence spread — min: {confMin:F4}, max: {confMax:F4}, average: {confAvg:F4}. ");
            }
            else
            {
                sb.Append("Confidence metrics were not available for all models. ");
            }

            foreach (var result in successful)
            {
                sb.Append($"{result.DisplayName} ({result.ArchitectureNotes}) predicted ");
                sb.Append($"{result.PredictedLabel ?? "N/A"} with confidence {result.Confidence?.ToString("F4") ?? "N/A"}. ");
            }

            if (ensemble.HasResult)
            {
                sb.Append($"Ensemble verdict: {ensemble.Label} — {ensemble.Method}. ");
            }
        }

        sb.Append(recommendation);
        return sb.ToString();
    }
}
