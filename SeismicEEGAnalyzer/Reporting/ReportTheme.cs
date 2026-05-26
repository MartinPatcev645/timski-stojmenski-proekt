using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace SeismicEEGAnalyzer.Reporting;

/// <summary>
/// Color palette, typography, and layout constants for the 5-page EEG report.
/// </summary>
internal static class ReportTheme
{
    public const int PageCount = 5;
    public const float MarginTopBottom = 50f;
    public const float MarginLeftRight = 60f;
    public const float ContentPaddingHorizontal = 60f;

    public const string FontSans = "Arial";
    public const string FontSerif = "Georgia";
    public const string FontMono = "Consolas";

    public static readonly Color HeaderDark = Color.FromHex("#0F1923");
    public static readonly Color BodyText = Color.FromHex("#1A1A1A");
    public static readonly Color MutedText = Color.FromHex("#3A3A3A");
    public static readonly Color SecondaryText = Color.FromHex("#7A8A9A");
    public static readonly Color Border = Color.FromHex("#E0DDD6");
    public static readonly Color Surface = Color.FromHex("#F7F5F0");
    public static readonly Color AccentBlue = Color.FromHex("#1A5FA5");
    public static readonly Color AccentBlueLight = Color.FromHex("#E6F1FB");

    public static readonly Color HeaderBrand = Color.FromHex("#6A8A9A");
    public static readonly Color HeaderSubtitle = Color.FromHex("#8FA3B8");
    public static readonly Color HeaderMetaLabel = Color.FromHex("#4A6070");
    public static readonly Color HeaderSeparator = Color.FromHex("#2A3A4A");
    public static readonly Color SectionLabel = Color.FromHex("#8FA3B8");
    public static readonly Color SectionRule = Color.FromHex("#1A3A5A");
    public static readonly Color GridGap = Color.FromHex("#E8E4DC");
    public static readonly Color FooterText = Color.FromHex("#9A9A9A");
    public static readonly Color FieldLabel = Color.FromHex("#9A9A9A");
    public static readonly Color PillBg = Color.FromHex("#E8E4DC");
    public static readonly Color PillText = Color.FromHex("#6A7A8A");
    public static readonly Color PipelineArrow = Color.FromHex("#C0B8AA");
    public static readonly Color BarTrack = Color.FromHex("#F0EDE8");
    public static readonly Color PredictionBg = Color.FromHex("#EAF3DE");
    public static readonly Color PredictionText = Color.FromHex("#2A4A2A");
    public static readonly Color BestAccuracyText = Color.FromHex("#0C447C");
    public static readonly Color FastestText = Color.FromHex("#27500A");
    public static readonly Color TableHeaderText = Color.FromHex("#8FA3B8");
    public static readonly Color TableRowAlt = Color.FromHex("#FAFAF7");
    public static readonly Color ConclusionBg = Color.FromHex("#F0F7FF");
    public static readonly Color ConclusionBody = Color.FromHex("#1A2A3A");
    public static readonly Color AnalysisBorder = Color.FromHex("#C8D8E8");
    public static readonly Color AnalysisBg = Color.FromHex("#F5F9FF");
    public static readonly Color RecLabel = Color.FromHex("#4A9FD4");
    public static readonly Color RecBody = Color.FromHex("#C8D8E8");

    public static readonly Color TrafficGreen = Color.FromHex("#2E8B3D");
    public static readonly Color TrafficYellow = Color.FromHex("#C9961A");
    public static readonly Color TrafficRed = Color.FromHex("#B33A3A");
    public static readonly Color TrafficGreenSoft = Color.FromHex("#E6F4E8");
    public static readonly Color TrafficYellowSoft = Color.FromHex("#FCF3DA");
    public static readonly Color TrafficRedSoft = Color.FromHex("#FAE5E5");

    public static readonly Color StatusSuccess = Color.FromHex("#2E8B3D");
    public static readonly Color StatusFallback = Color.FromHex("#C9961A");
    public static readonly Color StatusFailed = Color.FromHex("#B33A3A");

    public static readonly Color EnsembleBg = Color.FromHex("#0F3D2F");
    public static readonly Color EnsembleAccent = Color.FromHex("#7DD3A4");
    public static readonly Color EnsembleBody = Color.FromHex("#D0E8DA");

    public static readonly Color ArchTableHeader = Color.FromHex("#243B4A");
    public static readonly Color CoverGradientTop = Color.FromHex("#0F1923");
    public static readonly Color CoverGradientBottom = Color.FromHex("#1A2C3D");
    public static readonly Color CoverAccent = Color.FromHex("#4A9FD4");
    public static readonly Color SavingsBg = Color.FromHex("#0F2A3D");
    public static readonly Color SavingsAccent = Color.FromHex("#7DC3F0");
    public static readonly Color SavingsBody = Color.FromHex("#D0E0F0");

    public static Color ConfidenceBarColor(string displayName) =>
        MatchModel(displayName,
            Color.FromHex("#1A5FA5"),
            Color.FromHex("#5F5E5A"),
            Color.FromHex("#3B6D11"));

    public static Color LatencyBarColor(string displayName, bool isSlowest)
    {
        if (isSlowest && displayName.Contains("UniMSE", StringComparison.OrdinalIgnoreCase))
        {
            return Color.FromHex("#854F0B");
        }

        return MatchModel(displayName,
            Color.FromHex("#1A5FA5"),
            Color.FromHex("#5F5E5A"),
            Color.FromHex("#3B6D11"));
    }

    private static Color MatchModel(string displayName, Color eegFormer, Color uniMse, Color eegNet)
    {
        if (displayName.Contains("EEGFormer", StringComparison.OrdinalIgnoreCase))
        {
            return eegFormer;
        }

        if (displayName.Contains("UniMSE", StringComparison.OrdinalIgnoreCase))
        {
            return uniMse;
        }

        if (displayName.Contains("EEGNet", StringComparison.OrdinalIgnoreCase))
        {
            return eegNet;
        }

        return AccentBlue;
    }

    public static string FormatConfidence(double? confidence)
    {
        if (!confidence.HasValue)
        {
            return "N/A";
        }

        var v = confidence.Value;
        return v is >= 0 and <= 1 ? $"{v * 100:F1}%" : $"{v:F1}";
    }

    public static string FormatAgreement(bool allAgree, string details) =>
        allAgree ? "100%" : Truncate(details, 12);

    public static string Truncate(string text, int maxLen) =>
        text.Length <= maxLen ? text : text[..maxLen] + "…";

    public static (Color Fill, Color Soft, string Glyph) TrafficLight(double? confidence)
    {
        if (!confidence.HasValue)
        {
            return (TrafficRed, TrafficRedSoft, "●");
        }

        var v = confidence.Value;
        if (v > 0.70) return (TrafficGreen, TrafficGreenSoft, "●");
        if (v >= 0.50) return (TrafficYellow, TrafficYellowSoft, "●");
        return (TrafficRed, TrafficRedSoft, "●");
    }

    public static (Color Color, string Glyph, string Label) StatusBadge(string status)
    {
        return status switch
        {
            "Success" => (StatusSuccess, "OK", "Success"),
            "Fallback" => (StatusFallback, "!",  "Fallback"),
            _ => (StatusFailed, "X", "Failed"),
        };
    }
}
