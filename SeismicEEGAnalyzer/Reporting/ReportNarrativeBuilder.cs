using System.Text;
using SeismicEEGAnalyzer.Configuration;
using SeismicEEGAnalyzer.Models;

namespace SeismicEEGAnalyzer.Reporting;

/// <summary>
/// Builds long-form narrative text for the EEG comparison PDF (paper-style explanations).
/// </summary>
public sealed class ReportNarrativeBuilder
{
    private readonly ReportingOptions _reporting;
    private readonly ModelsOptions _models;
    private readonly HuggingFaceOptions _huggingFace;
    private readonly InferenceOptions _inference;
    private readonly string? _hubUsername;

    public ReportNarrativeBuilder(
        ReportingOptions reporting,
        ModelsOptions models,
        HuggingFaceOptions huggingFace,
        InferenceOptions inference,
        string? hubUsername = null)
    {
        _reporting = reporting;
        _models = models;
        _huggingFace = huggingFace;
        _inference = inference;
        _hubUsername = hubUsername;
    }

    private bool UseLocalInference =>
        string.Equals(_inference.Mode, "Local", StringComparison.OrdinalIgnoreCase);

    public ReportNarrativeContent Build(ComparisonSummary summary, EegInputMetadata input)
    {
        var successful = summary.Results.Where(r => r.Success).ToList();
        var failed = summary.Results.Where(r => !r.Success).ToList();
        var allFailed = successful.Count == 0;

        var methodology = BuildMethodology(input);
        return new ReportNarrativeContent
        {
            Title = _reporting.ApplicationName,
            Subtitle = _reporting.ReportSubtitle,
            CoverTitle = _reporting.ReportTitle,
            CoverSubtitle = _reporting.ReportSubtitle,
            BrandLine = $"{_reporting.ApplicationName} / Technical Report",
            ExecutiveSummaryParagraph = BuildExecutiveSummaryParagraph(summary, input, successful, failed, allFailed),
            ConclusionParagraph = BuildConclusionParagraph(summary),
            MethodologyLeadParagraph = BuildMethodologyLead(input),
            MethodologyOrchestration = BuildOrchestrationNote(),
            MethodologyInference = BuildInferenceNote(),
            MethodologyInputPreparation = BuildInputPreparationNote(input),
            PipelineSteps = BuildPipelineSteps(),
            AnalysisIntroNote =
                "The analysis below was produced by the Semantic Kernel orchestration step, optionally enriched by the " +
                "Hugging Face chat router summarization model when available.",
            PurposeParagraph = BuildPurposeParagraph(),
            ExecutiveSummaryParagraphs = BuildExecutiveSummary(summary, input, successful, failed, allFailed),
            SystemOverviewParagraphs = BuildSystemOverview(),
            MethodologyParagraphs = methodology,
            ExperimentalSetupBullets = BuildExperimentalSetup(input),
            ModelBackgroundNotes = BuildModelBackgroundNotes(),
            PerModelInterpretations = BuildPerModelInterpretations(summary),
            DiscussionParagraphs = BuildDiscussion(summary, successful, failed, allFailed),
            TroubleshootingBullets = BuildTroubleshooting(failed),
            NextStepsBullets = BuildNextSteps(allFailed),
            LimitationsBullets = BuildLimitations(input),
            MetricsSummaryLines = BuildMetricsSummary(summary, successful),
            AgreementSummary = summary.AgreementDetails,
            LatencySummary = string.Join(" → ", summary.LatencyRanking),
            ConfidenceSummary = FormatConfidenceSpread(summary),
            HubAccountLine = string.IsNullOrWhiteSpace(_hubUsername)
                ? "Hugging Face token validated at startup."
                : $"Hugging Face account: {_hubUsername}"
        };
    }

    private static string BuildExecutiveSummaryParagraph(
        ComparisonSummary summary,
        EegInputMetadata input,
        List<ModelResult> successful,
        List<ModelResult> failed,
        bool allFailed)
    {
        if (allFailed)
        {
            return $"This run evaluated three EEG models on {input.Description.ToLowerInvariant()} " +
                   $"({input.ChannelCount} channels, {input.SamplesPerChannel} samples/channel, {input.SampleRateHz} Hz). " +
                   "None returned a successful inference response; the pipeline completed aggregation and PDF export. " +
                   "Review methodology cards and appendix payloads for deployment errors.";
        }

        var peak = summary.ConfidenceMax.HasValue
            ? ReportTheme.FormatConfidence(summary.ConfidenceMax)
            : "N/A";
        var fastest = summary.LatencyRanking.FirstOrDefault() ?? "N/A";
        var agreement = summary.AllAgree ? "All successful models agreed on the top label." : summary.AgreementDetails;

        var text = $"Three models were invoked in parallel on {input.Description.ToLowerInvariant()}. " +
                   $"{successful.Count} of 3 completed successfully. {agreement} " +
                   $"Peak confidence among successful models was {peak}; fastest response was {fastest}.";

        if (summary.Ensemble.HasResult)
        {
            text += $" Ensemble verdict: {summary.Ensemble.Label} ({summary.Ensemble.Method}).";
        }

        if (failed.Count > 0)
        {
            text += $" {failed.Count} model(s) failed and are marked FAILED in the results table.";
        }

        return text;
    }

    private static string BuildConclusionParagraph(ComparisonSummary summary)
    {
        if (summary.Ensemble.HasResult)
        {
            return $"Ensemble verdict: {summary.Ensemble.Label} — {summary.Ensemble.Method}. " +
                   summary.RuleBasedRecommendation;
        }

        return summary.RuleBasedRecommendation;
    }

    private string BuildMethodologyLead(EegInputMetadata input) =>
        "Each model received an identical JSON-serialized 22×1000 channel×time matrix at 250 Hz. " +
        "Microsoft Semantic Kernel invoked RunEEGFormer, RunUniMSEEEG, and RunEEGNetv4 concurrently via Task.WhenAll; " +
        "metrics and ensemble voting were aggregated before optional LLM summarization and this " +
        $"{ReportTheme.PageCount}-page report was rendered with QuestPDF.";

    private string BuildOrchestrationNote() =>
        "Semantic Kernel imports EEGComparisonPlugin with three named functions — RunEEGFormer, RunUniMSEEEG, " +
        "RunEEGNetv4 — started with Task.WhenAll so wall-clock runtime reflects parallel execution rather than sequential calls. " +
        "Ensemble logic applies majority vote when two or more models agree; otherwise the highest-confidence model is chosen.";

    private string BuildInferenceNote()
    {
        if (UseLocalInference)
        {
            return "Local Python inference (local-eeg-inference/run_inference.py) with honest local checkpoints: " +
                   "EEGFormer → braindecode/biot-pretrained-prest-16chs, " +
                   "UniMSE-EEG → braindecode/codebrain-pretrained, " +
                   "EEGNetv4 → PierreGtch/EEGNetv4 (BNCI2014001). " +
                   $"Each subprocess has a {_inference.TimeoutSeconds}s timeout; on expiry the process is killed and the model is marked Failed. " +
                   "Model Status column: Success (clean inference), Fallback (low confidence, shape adapter, or degraded output), " +
                   "Failed (timeout, non-zero exit, or JSON parse error). First run may download weights.";
        }

        return $"HTTP POST to {_huggingFace.InferenceBaseUrl.TrimEnd('/')}/{{model_id}} with retries on 503 " +
               $"({_huggingFace.MaxRetries + 1} attempts, {_huggingFace.RetryBaseDelayMs} ms base backoff). " +
               $"Per-request timeout: {_huggingFace.RequestTimeoutSeconds}s.";
    }

    private string BuildInputPreparationNote(EegInputMetadata input) =>
        $"Synthetic right-hand motor imagery signal ({input.Description}). " +
        $"{input.ChannelCount}×{input.SamplesPerChannel} float matrix at {input.SampleRateHz} Hz ({input.DurationSeconds:F2}s). " +
        "Python preprocessing (applied once before all models): bandpass 0.5–40 Hz, notch 50 Hz, per-channel z-score. " +
        "Per-model channel/time resizing happens after preprocessing to match each checkpoint's native shape.";

    private static IReadOnlyList<(string Number, string Name)> BuildPipelineSteps() =>
    [
        ("01", "Generate MI signal"),
        ("02", "Serialize JSON"),
        ("03", "SK parallel"),
        ("04", "Preprocess & infer"),
        ("05", "Ensemble & PDF")
    ];

    private string BuildPurposeParagraph() =>
        $"{_reporting.ApplicationName} is a .NET 8 research tool that compares three public Hugging Face EEG models on the " +
        "same input signal. The goal is not only to record API responses, but to document how different architectures " +
        "(transformer feature extraction, multimodal zero-shot encoders, and compact CNN classifiers) behave under " +
        "identical preprocessing, parallel orchestration, and reporting. The generated PDF is intended to read like " +
        "a lab notebook or methods appendix: what was run, why, what succeeded or failed, and how to interpret the outcome.";

    private static List<string> BuildExecutiveSummary(
        ComparisonSummary summary,
        EegInputMetadata input,
        List<ModelResult> successful,
        List<ModelResult> failed,
        bool allFailed)
    {
        var paragraphs = new List<string>
        {
            $"This run evaluated three Hugging Face EEG models on {input.Description.ToLowerInvariant()}. " +
            $"The input contained {input.ChannelCount} channels, {input.SamplesPerChannel} samples per channel, " +
            $"{input.SampleRateHz} Hz sampling rate, and {input.DurationSeconds:F2} seconds total duration " +
            $"({input.ChannelCount}×{input.SamplesPerChannel} float matrix serialized as JSON)."
        };

        if (allFailed)
        {
            paragraphs.Add(
                "None of the three models returned a successful inference result in this run. " +
                "The comparison pipeline itself completed (parallel Semantic Kernel invocation, metric aggregation, " +
                "and PDF export), but every model endpoint responded with an error. " +
                "See Section 8 (Troubleshooting) for the most common causes and remediation steps.");
            paragraphs.Add($"Primary conclusion: {summary.RuleBasedRecommendation}");
            return paragraphs;
        }

        paragraphs.Add(
            $"{successful.Count} of 3 models completed successfully. " +
            $"{summary.AgreementDetails} " +
            (summary.ConfidenceAverage.HasValue
                ? $"Mean confidence among successful models: {summary.ConfidenceAverage:F4} (range {summary.ConfidenceMin:F4}–{summary.ConfidenceMax:F4}). "
                : string.Empty) +
            $"Fastest model by wall-clock latency: {summary.LatencyRanking.FirstOrDefault() ?? "N/A"}.");

        if (failed.Count > 0)
        {
            paragraphs.Add(
                $"{failed.Count} model(s) failed: {string.Join(", ", failed.Select(f => $"{f.DisplayName} ({f.ErrorMessage})"))}. " +
                "Successful models are still included in the comparison table and recommendation logic.");
        }

        paragraphs.Add($"Recommendation: {summary.RuleBasedRecommendation}");
        return paragraphs;
    }

    private List<string> BuildSystemOverview()
    {
        var step4 = UseLocalInference
            ? "(4) each function runs local Python inference (braindecode / public HF weights), (5) parse JSON results, "
            : "(4) each function calls the Hugging Face router inference API, (5) parse heterogeneous JSON responses, ";
        var inferenceService = UseLocalInference
            ? "LocalPythonInferenceService (Python subprocess), "
            : "HuggingFaceEEGService (HTTP, retries, parsing), ";

        return
        [
            "The application follows a linear pipeline: (1) generate or load a channel×time EEG matrix, " +
            "(2) serialize it to JSON, (3) invoke three Semantic Kernel plugin functions in parallel, " +
            step4 +
            "(6) aggregate latency/agreement/confidence in ComparisonAnalyzer, (7) optionally request an LLM summary " +
            "from the Hugging Face chat router, and (8) render this document with QuestPDF.",
            "Components: Program.cs (host and orchestration), EEGComparisonPlugin (RunEEGFormer / RunUniMSEEEG / RunEEGNetv4), " +
            inferenceService +
            "ComparisonAnalyzer (metrics), RouterSummarizationService (natural-language paragraph), PdfReportGenerator (this report)."
        ];
    }

    private List<string> BuildMethodology(EegInputMetadata input)
    {
        var models = new[] { _models.ModelA, _models.ModelB, _models.ModelC };
        var sb = new StringBuilder();
        sb.AppendLine("Models under test (same JSON payload for all):");
        foreach (var m in models)
        {
            sb.AppendLine($"• {m.DisplayName} — {m.Architecture}. Task: {m.Task}. Role: {m.Role}.");
            sb.AppendLine($"  Aspirational Hub id: {m.Id}");
            if (!string.IsNullOrWhiteSpace(m.LocalCheckpoint))
            {
                sb.AppendLine($"  Local checkpoint: {m.LocalCheckpoint}");
            }
            if (m.ClassLabels.Length > 0)
            {
                sb.AppendLine($"  Class labels: {string.Join(", ", m.ClassLabels)} ({m.NativeTask})");
            }
        }

        sb.AppendLine();
        if (UseLocalInference)
        {
            sb.Append(
                "Inference: Local Python (local-eeg-inference/run_inference.py) with braindecode checkpoints — " +
                "RunEEGFormer → braindecode/biot-pretrained-prest-16chs, " +
                "RunUniMSEEEG → braindecode/codebrain-pretrained, " +
                "RunEEGNetv4 → PierreGtch/EEGNetv4 (BNCI2014001). ");
            sb.Append($"Timeout {_inference.TimeoutSeconds}s per model; process killed on timeout (Status: Failed). ");
            sb.Append(
                "Fallback status when confidence < 10%, shape adapter used, or degraded output. ");
            sb.Append(
                "Configured Hub ids (EEGFormer, UniMSE-EEG, EEGNetv4_MI-combined) are not on serverless hf-inference; " +
                "local mode uses architecturally equivalent public weights documented honestly in this report.");
        }
        else
        {
            sb.Append("Inference: HTTP POST to ");
            sb.Append(_huggingFace.InferenceBaseUrl.TrimEnd('/'));
            sb.Append("/{model_id} with body {\"inputs\": float[][]}. ");
            sb.Append($"Timeout {_huggingFace.RequestTimeoutSeconds}s per attempt, up to {_huggingFace.MaxRetries + 1} attempts ");
            sb.Append($"with exponential backoff ({_huggingFace.RetryBaseDelayMs} ms base) when the hub returns 503 or \"model is loading\".");
        }
        sb.AppendLine();
        sb.Append("Orchestration: Microsoft Semantic Kernel imports EEGComparisonPlugin; RunEEGFormer, RunUniMSEEEG, and RunEEGNetv4 ");
        sb.Append("are started with Task.WhenAll so wall-clock time reflects parallel execution rather than sequential calls.");
        sb.AppendLine();
        sb.Append($"Input preparation: synthetic motor-imagery signal with mu ERD on C3 and beta ERS on C4 ({input.Description}). ");
        sb.Append("Python preprocessing: bandpass 0.5–40 Hz, notch 50 Hz, per-channel z-score (SciPy). ");
        sb.Append("Per-model shape adaptation (channel/time resize) occurs after preprocessing.");

        return [sb.ToString()];
    }

    private static List<string> BuildExperimentalSetup(EegInputMetadata input) =>
    [
        $"Matrix layout: float[{input.ChannelCount}][{input.SamplesPerChannel}] (channels × time samples)",
        $"Sampling rate: {input.SampleRateHz} Hz",
        $"Window duration: {input.DurationSeconds:F2} s",
        "Preprocessing: bandpass 0.5–40 Hz, notch 50 Hz, per-channel z-score (Python/SciPy)",
        "Signal: synthetic right-hand MI — mu ERD on C3, beta ERS on C4, Gaussian baseline noise",
        $"Serialization: System.Text.Json → single JSON array-of-arrays payload",
        "Evaluation type: same-sample multi-model comparison with ensemble majority vote"
    ];

    private Dictionary<string, string> BuildModelBackgroundNotes() =>
        new()
        {
            [_models.ModelA.DisplayName] =
                "EEGFormer is a transformer-style encoder aimed at learning rich temporal-spectral EEG representations. " +
                "On Hugging Face it is tagged for feature extraction; outputs may be embeddings rather than class labels, " +
                "which the parser summarizes as embedding_dim_N when no classification head is returned.",
            [_models.ModelB.DisplayName] =
                "UniMSE-EEG is a unified multimodal encoder designed for zero-shot and cross-modal EEG understanding. " +
                "It is useful when you want semantic alignment between EEG and other modalities without task-specific retraining.",
            [_models.ModelC.DisplayName] =
                "EEGNetv4 is a compact convolutional architecture widely used for motor imagery and BCI benchmarks. " +
                "It is efficient and interpretable relative to large transformers, but may expect task-specific input shapes " +
                "and label spaces from its Braindecode training recipe."
        };

    private Dictionary<string, string> BuildPerModelInterpretations(ComparisonSummary summary)
    {
        var map = new Dictionary<string, string>();
        foreach (var result in summary.Results)
        {
            map[result.DisplayName] = result.Success
                ? $"Inference succeeded in {result.LatencyMs} ms. Top label: {result.PredictedLabel ?? "N/A"}, " +
                  $"confidence {result.Confidence?.ToString("F4") ?? "N/A"}. " +
                  $"{result.ArchitectureNotes}. " +
                  "Interpretation: compare this label and confidence against the other models; if labels differ, " +
                  "check whether tasks differ (feature extraction vs classification) before treating disagreement as error."
                : $"Status FAILED after {result.LatencyMs} ms. Error: {result.ErrorMessage ?? "Unknown"}. " +
                  $"{result.ArchitectureNotes}. " +
                  InterpretFailure(result.ErrorMessage);
        }

        return map;
    }

    private static string InterpretFailure(string? error)
    {
        if (string.IsNullOrWhiteSpace(error))
        {
            return "No additional interpretation available.";
        }

        if (error.Contains("hf-inference", StringComparison.OrdinalIgnoreCase) ||
            error.Contains("not supported by provider", StringComparison.OrdinalIgnoreCase))
        {
            return "This usually means the model is not published on the serverless Hugging Face Inference Providers catalog. " +
                   "Custom EEG checkpoints often require a dedicated Inference Endpoint, a local transformers script, or Braindecode/MNE offline inference.";
        }

        if (error.Contains("401", StringComparison.OrdinalIgnoreCase))
        {
            return "Authentication failed — verify HF_TOKEN has Read and Inference Providers permissions.";
        }

        if (error.Contains("loading", StringComparison.OrdinalIgnoreCase))
        {
            return "The remote worker was cold-starting; retry later or deploy a dedicated endpoint for stable latency.";
        }

        return "Review raw JSON in the appendix and the model card for expected input tensor shape and pipeline task.";
    }

    private static List<string> BuildDiscussion(
        ComparisonSummary summary,
        List<ModelResult> successful,
        List<ModelResult> failed,
        bool allFailed)
    {
        var paragraphs = new List<string>();

        if (allFailed)
        {
            paragraphs.Add(
                "All three endpoints failed, which points to an infrastructure or deployment mismatch rather than a disagreement " +
                "between model architectures. Research EEG repositories are frequently published as weights and training code only; " +
                "they are not automatically available on the shared hf-inference router used by this project.");
            paragraphs.Add(
                "Architecturally, EEGFormer emphasizes representation learning, UniMSE-EEG emphasizes multimodal transfer, " +
                "and EEGNetv4 emphasizes efficient discriminative classification. A fair comparison requires each model to be invoked " +
                "through an API or runtime that matches its training pipeline (correct sampling rate, channel order, window length, and head).");
            paragraphs.Add(summary.ComparisonParagraph);
            return paragraphs;
        }

        paragraphs.Add(
            "When at least one model succeeds, latency ranking reflects network plus cold-start plus compute on the provider. " +
            "It is not a rigorous benchmark until inputs are aligned to each model card and endpoints are warm.");
        paragraphs.Add(summary.AgreementDetails);
        paragraphs.Add(summary.ComparisonParagraph);

        if (failed.Count > 0)
        {
            paragraphs.Add(
                "Partial failures are common in multi-model EEG studies because Hugging Face task tags, input schemas, and " +
                "hosted pipelines differ. Document failures explicitly rather than dropping models silently.");
        }

        return paragraphs;
    }

    private static List<string> BuildTroubleshooting(List<ModelResult> failed)
    {
        if (failed.Count == 0)
        {
            return ["No failures in this run."];
        }

        var bullets = new List<string>
        {
            "Confirm HF_TOKEN is set ($env:HF_TOKEN) and validated at startup.",
            "Confirm InferenceBaseUrl uses https://router.huggingface.co/hf-inference/models (legacy api-inference URLs are decommissioned).",
            "If error mentions hf-inference / not supported by provider: deploy Inference Endpoints or run models locally.",
            "Open each model card and verify expected input shape, Hz, and pipeline (feature-extraction vs classification).",
            "For 503 / model is loading: wait and retry; increase MaxRetries in appsettings.json.",
            "For schema errors: adapt preprocessing (channel count, window length, normalization) per model README."
        };

        foreach (var f in failed)
        {
            bullets.Add($"{f.DisplayName}: {f.ErrorMessage}");
        }

        return bullets;
    }

    private static List<string> BuildNextSteps(bool allFailed)
    {
        var steps = new List<string>
        {
            "Deploy each required model to a Hugging Face Inference Endpoint (or run offline) and point InferenceBaseUrl to that endpoint.",
            "Replace synthetic demo data with real EDF/BDF windows exported through MNE with documented channel mapping.",
            "Log per-model confusion matrices when labels are available (motor imagery classes, seizure vs non-seizure, etc.).",
            "Add ROC/threshold curves when models output probabilities on a held-out dataset.",
            "Re-run this report after successful inference to populate comparison tables with labels and confidence spread."
        };

        if (allFailed)
        {
            steps.Insert(0, "Priority: fix deployment path so at least one model returns 200 OK before tuning comparison logic.");
        }

        return steps;
    }

    private static List<string> BuildLimitations(EegInputMetadata input) =>
    [
        "Synthetic input is used for reproducibility; it does not represent clinical seizure morphology or cross-subject variability.",
        $"Demo window ({input.DurationSeconds:F2}s, {input.ChannelCount} ch) is preprocessed to 22×1000 but resized per model after filtering.",
        "BIOT and CodeBrain local checkpoints are not natively trained on motor imagery; class labels are applied by convention from appsettings.json.",
        "Per-model channel/window resizing after preprocessing is a known limitation for strict cross-model comparison.",
        "Confidence scores depend on each model's native softmax head; BIOT/CodeBrain labels are not clinically validated MI classes.",
        "LLM summarization may be unavailable; a rule-based paragraph is used as fallback."
    ];

    private static List<string> BuildMetricsSummary(ComparisonSummary summary, List<ModelResult> successful)
    {
        var lines = new List<string>
        {
            $"Models succeeded: {successful.Count} / {summary.Results.Count}",
            $"All labels agree: {(summary.AllAgree ? "Yes" : "No")}",
            $"Latency order: {string.Join(", ", summary.LatencyRanking)}"
        };

        if (summary.ConfidenceMin.HasValue)
        {
            lines.Add($"Confidence min / avg / max: {summary.ConfidenceMin:F4} / {summary.ConfidenceAverage:F4} / {summary.ConfidenceMax:F4}");
        }
        else
        {
            lines.Add("Confidence: not available (no successful classification scores)");
        }

        return lines;
    }

    private static string FormatConfidenceSpread(ComparisonSummary summary)
    {
        if (!summary.ConfidenceMin.HasValue)
        {
            return "N/A — no confidence values parsed.";
        }

        return $"min {summary.ConfidenceMin:F4}, average {summary.ConfidenceAverage:F4}, max {summary.ConfidenceMax:F4}";
    }
}

/// <summary>
/// Narrative blocks rendered into the PDF.
/// </summary>
public sealed class ReportNarrativeContent
{
    public string CoverTitle { get; init; } = string.Empty;
    public string CoverSubtitle { get; init; } = string.Empty;
    public string BrandLine { get; init; } = string.Empty;
    public string ExecutiveSummaryParagraph { get; init; } = string.Empty;
    public string ConclusionParagraph { get; init; } = string.Empty;
    public string MethodologyLeadParagraph { get; init; } = string.Empty;
    public string MethodologyOrchestration { get; init; } = string.Empty;
    public string MethodologyInference { get; init; } = string.Empty;
    public string MethodologyInputPreparation { get; init; } = string.Empty;
    public IReadOnlyList<(string Number, string Name)> PipelineSteps { get; init; } = Array.Empty<(string, string)>();
    public string AnalysisIntroNote { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string Subtitle { get; init; } = string.Empty;
    public string PurposeParagraph { get; init; } = string.Empty;
    public IReadOnlyList<string> ExecutiveSummaryParagraphs { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> SystemOverviewParagraphs { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> MethodologyParagraphs { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> ExperimentalSetupBullets { get; init; } = Array.Empty<string>();
    public IReadOnlyDictionary<string, string> ModelBackgroundNotes { get; init; } =
        new Dictionary<string, string>();
    public IReadOnlyDictionary<string, string> PerModelInterpretations { get; init; } =
        new Dictionary<string, string>();
    public IReadOnlyList<string> DiscussionParagraphs { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> TroubleshootingBullets { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> NextStepsBullets { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> LimitationsBullets { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> MetricsSummaryLines { get; init; } = Array.Empty<string>();
    public string AgreementSummary { get; init; } = string.Empty;
    public string LatencySummary { get; init; } = string.Empty;
    public string ConfidenceSummary { get; init; } = string.Empty;
    public string HubAccountLine { get; init; } = string.Empty;
}
