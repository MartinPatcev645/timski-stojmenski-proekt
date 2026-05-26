using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using SeismicEEGAnalyzer.Configuration;
using SeismicEEGAnalyzer.Models;
using SeismicEEGAnalyzer.Services;

namespace SeismicEEGAnalyzer.Reporting;

/// <summary>
/// Generates a 5-page branded technical PDF report using QuestPDF.
/// </summary>
public sealed class PdfReportGenerator
{
    private readonly OutputOptions _outputOptions;
    private readonly ReportingOptions _reportingOptions;
    private readonly ModelsOptions _modelsOptions;
    private readonly HuggingFaceOptions _huggingFaceOptions;
    private readonly InferenceOptions _inferenceOptions;
    private readonly PythonEnvironmentProbe? _pythonProbe;
    private readonly ResolvedHuggingFaceCredentials? _credentials;
    private readonly ILogger<PdfReportGenerator> _logger;

    public PdfReportGenerator(
        IOptions<OutputOptions> outputOptions,
        IOptions<ReportingOptions> reportingOptions,
        IOptions<ModelsOptions> modelsOptions,
        IOptions<HuggingFaceOptions> huggingFaceOptions,
        IOptions<InferenceOptions> inferenceOptions,
        ILogger<PdfReportGenerator> logger,
        ResolvedHuggingFaceCredentials? credentials = null,
        PythonEnvironmentProbe? pythonProbe = null)
    {
        _outputOptions = outputOptions.Value;
        _reportingOptions = reportingOptions.Value;
        _modelsOptions = modelsOptions.Value;
        _huggingFaceOptions = huggingFaceOptions.Value;
        _inferenceOptions = inferenceOptions.Value;
        _pythonProbe = pythonProbe;
        _credentials = credentials;
        _logger = logger;
    }

    public Task<string> GenerateAsync(
        ComparisonSummary summary,
        EegInputMetadata inputMetadata,
        TimeSpan totalRunTime,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var outputDir = Path.GetFullPath(_outputOptions.Directory);
        Directory.CreateDirectory(outputDir);

        var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        var fileName = $"EEGComparisonReport_{timestamp}.pdf";
        var filePath = Path.Combine(outputDir, fileName);

        var narrativeBuilder = new ReportNarrativeBuilder(
            _reportingOptions,
            _modelsOptions,
            _huggingFaceOptions,
            _inferenceOptions,
            _credentials?.HubUsername);
        var narrative = narrativeBuilder.Build(summary, inputMetadata);

        var inputJsonPath = SaveFullInputJson(outputDir, timestamp, inputMetadata.InputJson);
        var inputPreview = TruncateForPdf(inputMetadata.InputJson, _reportingOptions.AppendixInputPreviewMaxLength);
        var envInfo = BuildEnvironmentFields(totalRunTime);
        var generatedAt = DateTime.Now;
        var inputSpec = $"{inputMetadata.ChannelCount}ch × {inputMetadata.SamplesPerChannel} @ {inputMetadata.SampleRateHz} Hz";
        var brandLine = narrative.BrandLine;
        var confidentiality = _reportingOptions.ConfidentialityNote;
        var successful = summary.Results.Where(r => r.Success).ToList();
        var bestAccuracy = successful
            .OrderByDescending(r => r.Confidence ?? 0)
            .FirstOrDefault()?.DisplayName;
        var fastest = successful
            .OrderBy(r => r.LatencyMs)
            .FirstOrDefault()?.DisplayName;
        var bestLabel = summary.Ensemble.HasResult
            ? summary.Ensemble.Label
            : successful.OrderByDescending(r => r.Confidence ?? 0).FirstOrDefault()?.PredictedLabel;
        var modelNames = summary.Results.Select(r => r.DisplayName).ToList();
        var reportVersion = ResolveReportVersion();
        var modelDefinitions = new[] { _modelsOptions.ModelA, _modelsOptions.ModelB, _modelsOptions.ModelC };

        Document.Create(container =>
        {
            container.Page(page => ComposeCoverPage(
                page, narrative, generatedAt, brandLine, confidentiality, modelNames, reportVersion));
            container.Page(page => ComposeMethodologyPage(
                page, narrative, summary, brandLine, confidentiality));
            container.Page(page => ComposeResultsPage(
                page, summary, brandLine, confidentiality, bestAccuracy, fastest));
            container.Page(page => ComposeAnalysisPage(
                page, narrative, summary, brandLine, confidentiality, bestLabel, modelNames, modelDefinitions));
            container.Page(page => ComposeAppendixPage(
                page, summary, inputPreview, inputJsonPath, envInfo, brandLine, confidentiality));
        }).GeneratePdf(filePath);

        _logger.LogInformation("PDF report written to {FilePath}", filePath);
        return Task.FromResult(filePath);
    }

    private string ResolveReportVersion()
    {
        if (!string.IsNullOrWhiteSpace(_reportingOptions.Version))
        {
            return _reportingOptions.Version.Trim();
        }

        return Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "1.0.0";
    }

    private void ComposeCoverPage(
        PageDescriptor page,
        ReportNarrativeContent narrative,
        DateTime generatedAt,
        string brandLine,
        string confidentiality,
        List<string> modelNames,
        string version)
    {
        page.Size(PageSizes.A4);
        page.Margin(0);
        page.Content().Element(c => PdfReportComponents.CoverPage(
            c,
            _reportingOptions.ApplicationName,
            narrative.CoverTitle,
            narrative.CoverSubtitle,
            _reportingOptions.Author,
            _reportingOptions.Institution,
            version,
            generatedAt,
            confidentiality,
            modelNames));
    }

    private void ComposeMethodologyPage(
        PageDescriptor page,
        ReportNarrativeContent narrative,
        ComparisonSummary summary,
        string brandLine,
        string confidentiality)
    {
        page.Size(PageSizes.A4);
        page.Margin(0);
        page.DefaultTextStyle(x => x.FontFamily(ReportTheme.FontSans).FontSize(11).FontColor(ReportTheme.BodyText));

        page.Content().Column(column =>
        {
            column.Item().Element(c => PdfReportComponents.CompactHeader(c, brandLine, 2));

            column.Item().PaddingHorizontal(ReportTheme.ContentPaddingHorizontal).PaddingTop(16).Column(body =>
            {
                body.Item().Element(c => PdfReportComponents.SectionLabel(c, "Section 01", "Executive summary"));
                body.Item().PaddingTop(10).Text(narrative.ExecutiveSummaryParagraph)
                    .FontSize(12.5f).FontColor(ReportTheme.MutedText).LineHeight(1.7f);

                if (summary.Ensemble.HasResult)
                {
                    body.Item().PaddingTop(12).Element(c =>
                        PdfReportComponents.EnsembleResultBox(c, summary.Ensemble));
                }

                body.Item().PaddingTop(16).Element(c => PdfReportComponents.SectionLabel(c, "Section 02", "Methodology"));
                body.Item().PaddingTop(10).Text(narrative.MethodologyLeadParagraph)
                    .FontSize(12.5f).FontColor(ReportTheme.MutedText).LineHeight(1.6f);

                body.Item().Element(c => PdfReportComponents.SubsectionHeading(c, "Orchestration"));
                body.Item().Text(narrative.MethodologyOrchestration).FontSize(11).FontColor(ReportTheme.MutedText).LineHeight(1.5f);

                body.Item().Element(c => PdfReportComponents.SubsectionHeading(c, "Inference & error handling"));
                body.Item().Text(narrative.MethodologyInference).FontSize(11).FontColor(ReportTheme.MutedText).LineHeight(1.5f);

                body.Item().Element(c => PdfReportComponents.SubsectionHeading(c, "Input & preprocessing"));
                body.Item().Text(narrative.MethodologyInputPreparation).FontSize(11).FontColor(ReportTheme.MutedText).LineHeight(1.5f);

                body.Item().PaddingTop(12).Element(c => PdfReportComponents.PipelineRow(c, narrative.PipelineSteps));

                AppendModelCards(body, summary, narrative);
            });

            column.Item().ExtendVertical().PaddingHorizontal(ReportTheme.ContentPaddingHorizontal)
                .AlignBottom().PaddingBottom(8)
                .Element(c => PdfReportComponents.Footer(c, brandLine, confidentiality, "Page 2 / 5"));
        });
    }

    private void AppendModelCards(ColumnDescriptor body, ComparisonSummary summary, ReportNarrativeContent narrative)
    {
        var models = new[] { _modelsOptions.ModelA, _modelsOptions.ModelB, _modelsOptions.ModelC };
        foreach (var model in models)
        {
            var result = summary.Results.FirstOrDefault(r =>
                string.Equals(r.DisplayName, model.DisplayName, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(r.ModelId, model.Id, StringComparison.OrdinalIgnoreCase));
            var notes = narrative.ModelBackgroundNotes.TryGetValue(model.DisplayName, out var bg)
                ? $"{model.Role}. {bg}"
                : $"{model.Role}. {model.Architecture}";
            if (!string.IsNullOrWhiteSpace(model.LocalCheckpoint))
            {
                notes += $" Local checkpoint: {model.LocalCheckpoint}.";
            }
            if (result is not null && narrative.PerModelInterpretations.TryGetValue(result.DisplayName, out var interp))
            {
                notes = ReportTheme.Truncate(interp, 280);
            }

            body.Item().Element(c => PdfReportComponents.ModelCard(c, model, BuildEndpoint(model), notes));
        }
    }

    private string BuildEndpoint(ModelDefinition model)
    {
        if (string.Equals(_inferenceOptions.Mode, "Local", StringComparison.OrdinalIgnoreCase))
        {
            var checkpoint = string.IsNullOrWhiteSpace(model.LocalCheckpoint)
                ? model.Id
                : model.LocalCheckpoint;
            return $"local-eeg-inference/run_inference.py → {checkpoint}";
        }

        return $"{_huggingFaceOptions.InferenceBaseUrl.TrimEnd('/')}/{model.Id}";
    }

    private void ComposeResultsPage(
        PageDescriptor page,
        ComparisonSummary summary,
        string brandLine,
        string confidentiality,
        string? bestAccuracy,
        string? fastest)
    {
        page.Size(PageSizes.A4);
        page.Margin(0);
        page.DefaultTextStyle(x => x.FontFamily(ReportTheme.FontSans).FontSize(11).FontColor(ReportTheme.BodyText));

        page.Content().Column(column =>
        {
            column.Item().Element(c => PdfReportComponents.CompactHeader(c, brandLine, 3));

            column.Item().PaddingHorizontal(ReportTheme.ContentPaddingHorizontal).PaddingTop(12).Column(body =>
            {
                body.Item().Element(c => PdfReportComponents.SectionLabel(c, "Section 03", "Results & comparison"));
                body.Item().PaddingTop(8).Element(c => PdfReportComponents.ResultsTable(c, summary, bestAccuracy, fastest));

                if (summary.SequentialEstimateMs > 0 && summary.ParallelActualMs > 0)
                {
                    body.Item().PaddingTop(12).Element(c => PdfReportComponents.ParallelSavingsCallout(
                        c,
                        summary.SequentialEstimateMs,
                        summary.ParallelActualMs,
                        summary.ParallelSavingsMs,
                        summary.ParallelSpeedup));
                }

                body.Item().PaddingTop(14).Element(c => PdfReportComponents.SubsectionHeading(c, "Per-class probabilities"));
                body.Item().PaddingTop(6).Element(c => PdfReportComponents.ProbabilityTable(c, summary));

                var confidenceBars = BuildConfidenceBars(summary);
                if (confidenceBars.Count > 0)
                {
                    body.Item().Element(c => PdfReportComponents.BarChartSection(c, "Confidence scores", confidenceBars, isLatency: false));
                }

                var latencyBars = BuildLatencyBars(summary);
                if (latencyBars.Count > 0)
                {
                    body.Item().Element(c => PdfReportComponents.BarChartSection(c, "Latency comparison", latencyBars, isLatency: true));
                }
            });

            column.Item().ExtendVertical().PaddingHorizontal(ReportTheme.ContentPaddingHorizontal)
                .AlignBottom().PaddingBottom(8)
                .Element(c => PdfReportComponents.Footer(c, brandLine, confidentiality, "Page 3 / 5"));
        });
    }

    private void ComposeAnalysisPage(
        PageDescriptor page,
        ReportNarrativeContent narrative,
        ComparisonSummary summary,
        string brandLine,
        string confidentiality,
        string? bestLabel,
        List<string> modelNames,
        ModelDefinition[] modelDefinitions)
    {
        page.Size(PageSizes.A4);
        page.Margin(0);
        page.DefaultTextStyle(x => x.FontFamily(ReportTheme.FontSans).FontSize(11).FontColor(ReportTheme.BodyText));

        page.Content().Column(column =>
        {
            column.Item().Element(c => PdfReportComponents.CompactHeader(c, brandLine, 4));

            column.Item().PaddingHorizontal(ReportTheme.ContentPaddingHorizontal).PaddingTop(12).Column(body =>
            {
                body.Item().Element(c => PdfReportComponents.SectionLabel(c, "Section 04", "Analysis & recommendation"));
                body.Item().PaddingTop(8).Text(narrative.AnalysisIntroNote)
                    .FontSize(11).FontColor(ReportTheme.SecondaryText).LineHeight(1.5f);

                if (summary.Ensemble.HasResult)
                {
                    body.Item().PaddingTop(10).Element(c =>
                        PdfReportComponents.EnsembleResultBox(c, summary.Ensemble));
                }

                var analysis = string.IsNullOrWhiteSpace(summary.ComparisonParagraph)
                    ? summary.RuleBasedRecommendation
                    : summary.ComparisonParagraph;
                body.Item().PaddingTop(10).Element(c =>
                    PdfReportComponents.AnalysisBox(c, "AI-GENERATED ANALYSIS", analysis, bestLabel));

                body.Item().PaddingTop(10).Element(c =>
                    PdfReportComponents.RecommendationBox(c, summary.RuleBasedRecommendation, modelNames));

                body.Item().PaddingTop(16).Element(c => PdfReportComponents.SubsectionHeading(c, "Model architecture comparison"));
                body.Item().PaddingTop(8).Element(c =>
                    PdfReportComponents.ModelArchitectureTable(c, modelDefinitions));
            });

            column.Item().ExtendVertical().PaddingHorizontal(ReportTheme.ContentPaddingHorizontal)
                .AlignBottom().PaddingBottom(8)
                .Element(c => PdfReportComponents.Footer(c, brandLine, confidentiality, "Page 4 / 5"));
        });
    }

    private void ComposeAppendixPage(
        PageDescriptor page,
        ComparisonSummary summary,
        string inputPreview,
        string inputJsonPath,
        IReadOnlyList<(string Label, string Value)> envFields,
        string brandLine,
        string confidentiality)
    {
        page.Size(PageSizes.A4);
        page.Margin(0);
        page.DefaultTextStyle(x => x.FontFamily(ReportTheme.FontSans).FontSize(11).FontColor(ReportTheme.BodyText));

        page.Content().Column(column =>
        {
            column.Item().Element(c => PdfReportComponents.CompactHeader(c, brandLine, 5));

            column.Item().PaddingHorizontal(ReportTheme.ContentPaddingHorizontal).PaddingTop(12).Column(body =>
            {
                body.Item().Element(c =>
                    PdfReportComponents.AppendixSectionLabel(c, "Appendix", "Environment, status & raw payloads"));

                body.Item().PaddingTop(8).Element(c => PdfReportComponents.EnvironmentGrid(c, envFields));

                body.Item().PaddingTop(12).Element(c => PdfReportComponents.SubsectionHeading(c, "Model status summary"));
                body.Item().PaddingTop(6).Text(BuildStatusSummary(summary))
                    .FontSize(11).FontColor(ReportTheme.MutedText).LineHeight(1.6f);

                body.Item().PaddingTop(12).Element(c => PdfReportComponents.MonoBlock(c, "Input payload (preview)", inputPreview));
                body.Item().PaddingTop(4).Text($"Full input file: {inputJsonPath}")
                    .FontSize(9).FontColor(ReportTheme.SecondaryText);

                body.Item().PaddingTop(14).Element(c =>
                    PdfReportComponents.SubsectionHeading(c, "Raw model responses (truncated)"));

                foreach (var result in summary.Results)
                {
                    var raw = result.RawJson ?? "(empty)";
                    if (raw.Length > _reportingOptions.RawOutputTruncateLength)
                    {
                        raw = raw[.._reportingOptions.RawOutputTruncateLength] +
                              "... (truncated — see output folder)";
                    }

                    body.Item().PaddingTop(6).Element(c =>
                        PdfReportComponents.MonoBlock(
                            c,
                            $"{result.DisplayName} — {result.ModelStatus}",
                            raw,
                            uppercaseLabel: false));
                }
            });

            column.Item().PaddingHorizontal(ReportTheme.ContentPaddingHorizontal).PaddingTop(8)
                .Element(c => PdfReportComponents.Footer(
                    c, brandLine, confidentiality, "Page 5 / 5 — End of report"));

            column.Item().Height(6).Background(ReportTheme.HeaderDark);
        });
    }

    private static string BuildStatusSummary(ComparisonSummary summary)
    {
        var sb = new StringBuilder();
        foreach (var result in summary.Results)
        {
            var status = string.IsNullOrEmpty(result.ModelStatus)
                ? (result.Success ? "Success" : "Failed")
                : result.ModelStatus;
            sb.Append($"• {result.DisplayName}: {status}");
            if (!result.Success && !string.IsNullOrWhiteSpace(result.ErrorMessage))
            {
                sb.Append($" — {ReportTheme.Truncate(result.ErrorMessage, 80)}");
            }
            else if (result.Success)
            {
                sb.Append($" — {result.PredictedLabel ?? "N/A"} ({ReportTheme.FormatConfidence(result.Confidence)})");
            }
            sb.AppendLine();
        }

        return sb.ToString().TrimEnd();
    }

    private static List<PdfReportComponents.BarChartEntry> BuildConfidenceBars(ComparisonSummary summary)
    {
        var successful = summary.Results.Where(r => r.Success && r.Confidence.HasValue).ToList();
        if (successful.Count == 0)
        {
            return [];
        }

        var max = successful.Max(r => r.Confidence!.Value);
        if (max <= 0)
        {
            return [];
        }

        return successful
            .OrderByDescending(r => r.Confidence)
            .Select(r => new PdfReportComponents.BarChartEntry(
                r.DisplayName,
                r.Confidence!.Value / max,
                ReportTheme.FormatConfidence(r.Confidence),
                ReportTheme.ConfidenceBarColor(r.DisplayName)))
            .ToList();
    }

    private static List<PdfReportComponents.BarChartEntry> BuildLatencyBars(ComparisonSummary summary)
    {
        var successful = summary.Results.Where(r => r.Success).ToList();
        if (successful.Count == 0)
        {
            return [];
        }

        var maxLatency = successful.Max(r => r.LatencyMs);
        if (maxLatency <= 0)
        {
            return [];
        }

        return successful
            .OrderBy(r => r.LatencyMs)
            .Select(r =>
            {
                var isSlowest = r.LatencyMs == maxLatency;
                return new PdfReportComponents.BarChartEntry(
                    r.DisplayName,
                    (double)r.LatencyMs / maxLatency,
                    $"{r.LatencyMs} ms",
                    ReportTheme.LatencyBarColor(r.DisplayName, isSlowest));
            })
            .ToList();
    }

    private List<(string Label, string Value)> BuildEnvironmentFields(TimeSpan totalRunTime)
    {
        var skVersion = typeof(Microsoft.SemanticKernel.Kernel).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? typeof(Microsoft.SemanticKernel.Kernel).Assembly.GetName().Version?.ToString()
            ?? "unknown";
        var questVersion = typeof(QuestPDF.Settings).Assembly.GetName().Version?.ToString() ?? "unknown";
        var target = Assembly.GetExecutingAssembly()
            .GetCustomAttribute<TargetFrameworkAttribute>()?.FrameworkName ?? "net8.0";

        var inferenceApi = string.Equals(_inferenceOptions.Mode, "Local", StringComparison.OrdinalIgnoreCase)
            ? "Local Python (braindecode)"
            : _huggingFaceOptions.InferenceBaseUrl;

        var cpu = $"{Environment.ProcessorCount} cores, {RuntimeInformation.ProcessArchitecture}";

        var ramGb = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / (1024.0 * 1024.0 * 1024.0);
        var os = RuntimeInformation.OSDescription;

        var pythonInfo = _pythonProbe?.GetInfo();
        var pythonVersion = pythonInfo?.PythonVersion ?? "unknown";
        var braindecodeVersion = pythonInfo?.BraindecodeVersion ?? "unknown";
        var scipyVersion = pythonInfo?.ScipyVersion ?? "unknown";

        return
        [
            ("Runtime", target),
            ("OS", os),
            ("CPU", cpu),
            ("RAM available", $"{ramGb:F1} GB"),
            ("SK version", skVersion),
            ("PDF lib", $"QuestPDF {questVersion}"),
            ("Inference", inferenceApi),
            ("Python", pythonVersion),
            ("braindecode", braindecodeVersion),
            ("scipy", scipyVersion),
            ("Timestamp", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")),
            ("Total run time", PdfReportComponents.FormatDuration(totalRunTime))
        ];
    }

    private static string TruncateForPdf(string text, int maxLength)
    {
        if (string.IsNullOrEmpty(text) || text.Length <= maxLength)
        {
            return text;
        }

        return text[..maxLength] + "... (truncated — see full file in output folder)";
    }

    private static string SaveFullInputJson(string outputDir, string timestamp, string inputJson)
    {
        var path = Path.Combine(outputDir, $"input_payload_{timestamp}.json");
        File.WriteAllText(path, inputJson);
        return path;
    }
}
