using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using QuestPDF.Infrastructure;
using SeismicEEGAnalyzer.Configuration;
using SeismicEEGAnalyzer.Models;

namespace SeismicEEGAnalyzer.Reporting;

/// <summary>
/// Generates a sample PDF without Hugging Face or inference (smoke verification).
/// </summary>
internal static class PdfReportSmoke
{
    public static async Task<string> RunAsync()
    {
        QuestPDF.Settings.License = LicenseType.Community;

        var smokeProbs = new Dictionary<string, double>
        {
            ["Left Hand"] = 0.83,
            ["Right Hand"] = 0.11,
            ["Feet"] = 0.04,
            ["Tongue"] = 0.02,
        };

        var summary = new ComparisonSummary
        {
            Results =
            [
                new ModelResult("ModelA", "Alaa-Lab/EEGFormer", "EEGFormer", true, "Left Hand", 0.873, 420,
                    """{"label":"Left Hand","score":0.873}""", null, "Transformer encoder",
                    AllClassProbabilities: smokeProbs, ModelStatus: "Success",
                    LocalCheckpoint: "braindecode/biot-pretrained-prest-16chs"),
                new ModelResult("ModelB", "DL4mHealth/UniMSE-EEG", "UniMSE-EEG", true, "Left Hand", 0.761, 890,
                    """{"label":"Left Hand","score":0.761}""", null, "Multimodal encoder",
                    AllClassProbabilities: smokeProbs, ModelStatus: "Success",
                    LocalCheckpoint: "braindecode/codebrain-pretrained"),
                new ModelResult("ModelC", "braindecode/EEGNetv4_MI-combined", "EEGNetv4 MI-combined", true,
                    "Left Hand", 0.829, 310,
                    """{"label":"Left Hand","score":0.829}""", null, "Compact CNN",
                    AllClassProbabilities: smokeProbs, ModelStatus: "Success",
                    LocalCheckpoint: "PierreGtch/EEGNetv4 (BNCI2014001 variant)")
            ],
            LatencyRanking = ["EEGNetv4 MI-combined", "EEGFormer", "UniMSE-EEG"],
            AllAgree = true,
            AgreementDetails = "All models agree on label: Left Hand",
            ConfidenceMin = 0.761,
            ConfidenceMax = 0.873,
            ConfidenceAverage = 0.821,
            RuleBasedRecommendation =
                "Recommended model: EEGFormer (label: Left Hand, confidence: 0.8730, latency: 420 ms).",
            ComparisonParagraph =
                "Three models agreed on Left Hand. EEGFormer achieved the highest confidence; EEGNetv4 was fastest.",
            Ensemble = new EnsembleResult(true, "Left Hand", "Majority vote (3/3)", 0.821,
                new[] { "EEGFormer", "UniMSE-EEG", "EEGNetv4 MI-combined" }),
            SequentialEstimateMs = 1620,
            ParallelActualMs = 920,
        };

        var input = new EegInputMetadata
        {
            ChannelCount = 22,
            SamplesPerChannel = 1000,
            SampleRateHz = 250,
            DurationSeconds = 4.0,
            Description = "Synthetic motor-imagery-shaped demo signal",
            InputJson = "[[0.1,0.2],[0.3,0.4]]"
        };

        var generator = new PdfReportGenerator(
            Options.Create(new OutputOptions { Directory = "./output" }),
            Options.Create(new ReportingOptions()),
            Options.Create(new ModelsOptions
            {
                ModelA = new ModelDefinition
                {
                    Id = "Alaa-Lab/EEGFormer",
                    DisplayName = "EEGFormer",
                    Architecture = "Transformer encoder",
                    Role = "Feature extraction",
                    Task = "feature-extraction",
                    HubUrl = "https://huggingface.co/Alaa-Lab/EEGFormer",
                    LocalCheckpoint = "braindecode/biot-pretrained-prest-16chs",
                    ClassLabels = new[] { "Left Hand", "Right Hand" },
                    NativeTask = "Binary pretraining proxy",
                    Parameters = "~3.2M",
                    TrainingDataset = "PREST",
                    ClinicalTask = "Feature extraction"
                },
                ModelB = new ModelDefinition
                {
                    Id = "DL4mHealth/UniMSE-EEG",
                    DisplayName = "UniMSE-EEG",
                    Architecture = "Unified multimodal encoder",
                    Role = "Zero-shot classification",
                    Task = "zero-shot-classification",
                    HubUrl = "https://huggingface.co/DL4mHealth/UniMSE-EEG",
                    LocalCheckpoint = "braindecode/codebrain-pretrained",
                    ClassLabels = new[] { "Left Hand", "Right Hand" },
                    NativeTask = "Pretrained encoder (CodeBrain)",
                    Parameters = "~28M",
                    TrainingDataset = "Multi-domain EEG",
                    ClinicalTask = "Zero-shot classify"
                },
                ModelC = new ModelDefinition
                {
                    Id = "braindecode/EEGNetv4_MI-combined",
                    DisplayName = "EEGNetv4 MI-combined",
                    Architecture = "Compact convolutional EEGNet",
                    Role = "Motor imagery classification",
                    Task = "audio-classification",
                    HubUrl = "https://huggingface.co/braindecode/EEGNetv4_MI-combined",
                    LocalCheckpoint = "PierreGtch/EEGNetv4 (BNCI2014001 variant)",
                    ClassLabels = new[] { "Left Hand", "Right Hand", "Feet", "Tongue" },
                    NativeTask = "4-class motor imagery",
                    Parameters = "~3K",
                    TrainingDataset = "BNCI2014001",
                    ClinicalTask = "MI BCI classify"
                }
            }),
            Options.Create(new HuggingFaceOptions
            {
                InferenceBaseUrl = "https://router.huggingface.co/hf-inference/models"
            }),
            Options.Create(new InferenceOptions { Mode = "Local" }),
            NullLogger<PdfReportGenerator>.Instance);

        return await generator.GenerateAsync(summary, input, TimeSpan.FromSeconds(12.4));
    }
}
