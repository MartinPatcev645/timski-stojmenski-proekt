using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel;
using QuestPDF.Infrastructure;
using SeismicEEGAnalyzer.Comparison;
using SeismicEEGAnalyzer.Configuration;
using SeismicEEGAnalyzer.Models;
using SeismicEEGAnalyzer.Plugins;
using SeismicEEGAnalyzer.Reporting;
using SeismicEEGAnalyzer.Services;

QuestPDF.Settings.License = LicenseType.Community;

if (string.Equals(Environment.GetEnvironmentVariable("SEISMIC_PDF_SMOKE"), "1", StringComparison.Ordinal))
{
    var smokePath = await PdfReportSmoke.RunAsync().ConfigureAwait(false);
    Console.WriteLine($"Smoke PDF: {smokePath}");
    return 0;
}

var builder = Host.CreateApplicationBuilder(args);

builder.Configuration
    .SetBasePath(AppContext.BaseDirectory)
    .AddJsonFile("appsettings.json", optional: false, reloadOnChange: false)
    .AddEnvironmentVariables();

builder.Logging.ClearProviders();
builder.Logging.AddConsole();

builder.Services.Configure<HuggingFaceOptions>(
    builder.Configuration.GetSection(HuggingFaceOptions.SectionName));
builder.Services.Configure<ModelsOptions>(
    builder.Configuration.GetSection(ModelsOptions.SectionName));
builder.Services.Configure<EegInputOptions>(
    builder.Configuration.GetSection(EegInputOptions.SectionName));
builder.Services.Configure<SemanticKernelOptions>(
    builder.Configuration.GetSection(SemanticKernelOptions.SectionName));
builder.Services.Configure<OutputOptions>(
    builder.Configuration.GetSection(OutputOptions.SectionName));
builder.Services.Configure<ReportingOptions>(
    builder.Configuration.GetSection(ReportingOptions.SectionName));
builder.Services.Configure<InferenceOptions>(
    builder.Configuration.GetSection(InferenceOptions.SectionName));
builder.Services.Configure<LocalInferenceOptions>(
    builder.Configuration.GetSection(LocalInferenceOptions.SectionName));

var hfToken = ResolveHuggingFaceToken(builder.Configuration);
if (!HuggingFaceTokenValidator.IsPlausibleFormat(hfToken))
{
    Console.Error.WriteLine(
        "ERROR: Hugging Face token is missing or looks like a placeholder. " +
        "Set a real token: $env:HF_TOKEN = \"hf_...\" (from https://huggingface.co/settings/tokens). " +
        "Do not use hf_your_token_here or hf_PLACEHOLDER.");
    return 1;
}

string hubUsername;
try
{
    hubUsername = await HuggingFaceTokenValidator.ValidateWithHubAsync(hfToken).ConfigureAwait(false);
    Console.WriteLine($"Hugging Face token validated for user: {hubUsername}");
}
catch (Exception ex)
{
    Console.Error.WriteLine($"ERROR: {ex.Message}");
    return 1;
}

var credentials = new ResolvedHuggingFaceCredentials(hfToken, hubUsername);
builder.Services.AddSingleton(credentials);

builder.Services.AddHttpClient<HuggingFaceEEGService>(client =>
{
    client.Timeout = Timeout.InfiniteTimeSpan;
});
builder.Services.AddHttpClient<RouterSummarizationService>(client =>
{
    client.Timeout = Timeout.InfiniteTimeSpan;
});
var inferenceMode = builder.Configuration[$"{InferenceOptions.SectionName}:Mode"]
    ?.Trim() ?? "Local";

if (string.Equals(inferenceMode, "Local", StringComparison.OrdinalIgnoreCase))
{
    builder.Services.AddSingleton<IEEGInferenceService, LocalPythonInferenceService>();
    Console.WriteLine(
        "Inference mode: Local (Python/braindecode). " +
        "Research EEG models are not on serverless hf-inference.");
}
else
{
    builder.Services.AddSingleton<IEEGInferenceService>(sp =>
        sp.GetRequiredService<HuggingFaceEEGService>());
    Console.WriteLine("Inference mode: HuggingFaceRouter (serverless hf-inference).");
}
builder.Services.AddSingleton<EEGInputProvider>();
builder.Services.AddSingleton<ComparisonAnalyzer>();
builder.Services.AddSingleton<PythonEnvironmentProbe>();
builder.Services.AddSingleton<PdfReportGenerator>();
builder.Services.AddTransient<EEGComparisonPlugin>();

var skOptions = builder.Configuration
    .GetSection(SemanticKernelOptions.SectionName)
    .Get<SemanticKernelOptions>() ?? new SemanticKernelOptions();

builder.Services.AddSingleton(_ => Kernel.CreateBuilder().Build());

using var host = builder.Build();
var logger = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("SeismicEEGAnalyzer");

try
{
    var inputProvider = host.Services.GetRequiredService<EEGInputProvider>();
    var channelData = inputProvider.GenerateChannelData();
    var inputMetadata = inputProvider.CreateMetadata(channelData);
    var inputJson = inputMetadata.InputJson;

    logger.LogInformation(
        "Generated EEG input: {Channels} channels, {Samples} samples/channel, {Rate} Hz",
        inputMetadata.ChannelCount,
        inputMetadata.SamplesPerChannel,
        inputMetadata.SampleRateHz);

    var kernel = host.Services.GetRequiredService<Kernel>();
    var plugin = host.Services.GetRequiredService<EEGComparisonPlugin>();
    kernel.ImportPluginFromObject(plugin, "EEGComparison");

    using var cts = new CancellationTokenSource();
    Console.CancelKeyPress += (_, e) =>
    {
        e.Cancel = true;
        cts.Cancel();
    };

    var kernelArgs = new KernelArguments { ["inputJson"] = inputJson };

    logger.LogInformation("Invoking three EEG models in parallel via Semantic Kernel...");

    var runStopwatch = Stopwatch.StartNew();
    var parallelStopwatch = Stopwatch.StartNew();

    var taskA = kernel.InvokeAsync<ModelResult>(
        "EEGComparison", "RunEEGFormer", kernelArgs, cts.Token);
    var taskB = kernel.InvokeAsync<ModelResult>(
        "EEGComparison", "RunUniMSEEEG", kernelArgs, cts.Token);
    var taskC = kernel.InvokeAsync<ModelResult>(
        "EEGComparison", "RunEEGNetv4", kernelArgs, cts.Token);

    var resultArray = await Task.WhenAll(taskA, taskB, taskC).ConfigureAwait(false);
    parallelStopwatch.Stop();
    var parallelWallClock = parallelStopwatch.Elapsed;
    var results = resultArray
        .Select((r, i) => r ?? CreateMissingResult(i))
        .ToArray();

    foreach (var result in results)
    {
        if (result.Success)
        {
            logger.LogInformation(
                "{Model}: label={Label}, confidence={Confidence}, latency={Latency}ms",
                result.DisplayName,
                result.PredictedLabel,
                result.Confidence,
                result.LatencyMs);
        }
        else
        {
            logger.LogWarning(
                "{Model}: FAILED — {Error}",
                result.DisplayName,
                result.ErrorMessage);
        }
    }

    var analyzer = host.Services.GetRequiredService<ComparisonAnalyzer>();
    var summary = analyzer.Analyze(results, parallelWallClock);

    logger.LogInformation(
        "Parallel execution: {ParallelMs} ms wall-clock vs {SequentialMs} ms sequential estimate ({Savings} ms saved, {Speedup:F2}x speedup)",
        summary.ParallelActualMs,
        summary.SequentialEstimateMs,
        summary.ParallelSavingsMs,
        summary.ParallelSpeedup);

    var summarizer = host.Services.GetRequiredService<RouterSummarizationService>();
    summary.ComparisonParagraph = await GenerateComparisonParagraphAsync(
        summarizer,
        skOptions,
        summary,
        logger,
        cts.Token).ConfigureAwait(false);

    runStopwatch.Stop();

    var pdfGenerator = host.Services.GetRequiredService<PdfReportGenerator>();
    var pdfPath = await pdfGenerator.GenerateAsync(
            summary,
            inputMetadata,
            runStopwatch.Elapsed,
            cts.Token)
        .ConfigureAwait(false);

    logger.LogInformation("Report saved to: {PdfPath}", pdfPath);
    Console.WriteLine($"PDF report: {pdfPath}");
    return 0;
}
catch (Exception ex)
{
    logger.LogError(ex, "Application failed.");
    Console.Error.WriteLine($"Fatal error: {ex.Message}");
    return 1;
}

static string ResolveHuggingFaceToken(IConfiguration configuration)
{
    var envToken = Environment.GetEnvironmentVariable("HF_TOKEN");
    if (!string.IsNullOrWhiteSpace(envToken))
    {
        return envToken.Trim();
    }

    return configuration[$"{HuggingFaceOptions.SectionName}:Token"]?.Trim() ?? string.Empty;
}

static async Task<string> GenerateComparisonParagraphAsync(
    RouterSummarizationService summarizer,
    SemanticKernelOptions skOptions,
    ComparisonSummary summary,
    ILogger logger,
    CancellationToken cancellationToken)
{
    var payload = JsonSerializer.Serialize(new
    {
        summary.LatencyRanking,
        summary.AllAgree,
        summary.AgreementDetails,
        summary.ConfidenceMin,
        summary.ConfidenceMax,
        summary.ConfidenceAverage,
        summary.QualitativeNotes,
        Results = summary.Results.Select(r => new
        {
            r.DisplayName,
            r.Success,
            r.PredictedLabel,
            r.Confidence,
            r.LatencyMs,
            r.ArchitectureNotes,
            r.ErrorMessage
        })
    });

    var prompt = skOptions.SummarizationPromptTemplate.Replace(
        "{{$input}}",
        payload,
        StringComparison.Ordinal);

    var text = await summarizer.SummarizeAsync(prompt, cancellationToken).ConfigureAwait(false);
    if (!string.IsNullOrWhiteSpace(text))
    {
        return text;
    }

    logger.LogWarning("Router summarization unavailable; using rule-based fallback.");
    return summary.ComparisonParagraph;
}

static ModelResult CreateMissingResult(int index)
{
    var keys = new[] { "ModelA", "ModelB", "ModelC" };
    var key = keys[Math.Clamp(index, 0, keys.Length - 1)];
    return new ModelResult(
        ModelKey: key,
        ModelId: key,
        DisplayName: key,
        Success: false,
        PredictedLabel: null,
        Confidence: null,
        LatencyMs: 0,
        RawJson: string.Empty,
        ErrorMessage: "Kernel invocation returned no result.",
        ArchitectureNotes: string.Empty,
        AllClassProbabilities: null,
        ModelStatus: "Failed",
        LocalCheckpoint: string.Empty);
}
