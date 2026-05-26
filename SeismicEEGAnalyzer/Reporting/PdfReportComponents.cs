using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using SeismicEEGAnalyzer.Configuration;
using SeismicEEGAnalyzer.Models;

namespace SeismicEEGAnalyzer.Reporting;

/// <summary>
/// Reusable QuestPDF layout fragments for the 4-page EEG report.
/// </summary>
internal static class PdfReportComponents
{
    public static void CoverHeader(
        IContainer container,
        string brandLine,
        string title,
        string subtitle,
        DateTime generatedAt,
        TimeSpan totalRunTime,
        string inputSpec)
    {
        container.Background(ReportTheme.HeaderDark).Column(col =>
        {
            col.Item().PaddingHorizontal(ReportTheme.ContentPaddingHorizontal).PaddingTop(28).Column(inner =>
            {
                inner.Item().Text(brandLine.ToUpperInvariant())
                    .FontFamily(ReportTheme.FontSans).FontSize(9).FontColor(ReportTheme.HeaderBrand);
                inner.Item().PaddingTop(10).Text(title)
                    .FontFamily(ReportTheme.FontSerif).FontSize(26).FontColor(Colors.White);
                inner.Item().PaddingTop(6).Text(subtitle)
                    .FontFamily(ReportTheme.FontSans).FontSize(14).FontColor(ReportTheme.HeaderSubtitle);
                inner.Item().PaddingTop(16).LineHorizontal(0.5f).LineColor(ReportTheme.HeaderSeparator);
                inner.Item().PaddingTop(12).Row(row =>
                {
                    MetaCell(row, "Generated", generatedAt.ToString("yyyy-MM-dd HH:mm"));
                    MetaCell(row, "Runtime", FormatDuration(totalRunTime));
                    MetaCell(row, "Input spec", inputSpec);
                    MetaCell(row, "Page count", ReportTheme.PageCount.ToString());
                });
            });
            col.Item().Height(24);
        });
    }

    private static void MetaCell(RowDescriptor row, string label, string value)
    {
        row.RelativeItem().Column(c =>
        {
            c.Item().Text(label.ToUpperInvariant())
                .FontFamily(ReportTheme.FontSans).FontSize(10).FontColor(ReportTheme.HeaderMetaLabel);
            c.Item().PaddingTop(2).Text(value)
                .FontFamily(ReportTheme.FontSans).FontSize(11).FontColor(ReportTheme.HeaderSubtitle);
        });
    }

    public static void CompactHeader(IContainer container, string brandLine, int pageNumber)
    {
        container.Background(ReportTheme.HeaderDark).Height(36).PaddingHorizontal(ReportTheme.ContentPaddingHorizontal)
            .Row(row =>
            {
                row.RelativeItem().AlignMiddle().Text(brandLine)
                    .FontFamily(ReportTheme.FontSans).FontSize(9).FontColor(ReportTheme.HeaderBrand);
                row.ConstantItem(80).AlignMiddle().AlignRight().Text($"Page {pageNumber} / {ReportTheme.PageCount}")
                    .FontFamily(ReportTheme.FontSans).FontSize(9).FontColor(ReportTheme.HeaderSubtitle);
            });
    }

    public static void SectionLabel(IContainer container, string sectionNumber, string sectionTitle)
    {
        container.Column(col =>
        {
            col.Item().Text(sectionNumber.ToUpperInvariant())
                .FontFamily(ReportTheme.FontSans).FontSize(9).FontColor(ReportTheme.SectionLabel);
            col.Item().PaddingTop(4).Width(32).Height(2).Background(ReportTheme.SectionRule);
            col.Item().PaddingTop(8).Text(sectionTitle)
                .FontFamily(ReportTheme.FontSerif).FontSize(17).FontColor(ReportTheme.BodyText);
        });
    }

    public static void AppendixSectionLabel(IContainer container, string label, string title)
    {
        container.Column(col =>
        {
            col.Item().Text(label.ToUpperInvariant())
                .FontFamily(ReportTheme.FontSans).FontSize(9).FontColor(ReportTheme.SectionLabel);
            col.Item().PaddingTop(4).Width(32).Height(2).Background(ReportTheme.SectionRule);
            col.Item().PaddingTop(6).Text(title)
                .FontFamily(ReportTheme.FontSerif).FontSize(14).FontColor(ReportTheme.BodyText);
        });
    }

    public static void Footer(IContainer container, string brand, string centerNote, string pageLabel)
    {
        container.BorderTop(0.5f).BorderColor(ReportTheme.GridGap).PaddingTop(8).Row(row =>
        {
            row.RelativeItem().Text(brand).FontFamily(ReportTheme.FontSans).FontSize(10).FontColor(ReportTheme.FooterText);
            row.RelativeItem().AlignCenter().Text(centerNote)
                .FontFamily(ReportTheme.FontSans).FontSize(10).FontColor(ReportTheme.FooterText);
            row.RelativeItem().AlignRight().Text(pageLabel)
                .FontFamily(ReportTheme.FontSans).FontSize(10).FontColor(ReportTheme.FooterText);
        });
    }

    public static void MetricGrid(IContainer container, params (string Value, string Label)[] metrics)
    {
        container.Table(table =>
        {
            table.ColumnsDefinition(c =>
            {
                for (var i = 0; i < metrics.Length; i++)
                {
                    c.RelativeColumn();
                }
            });

            foreach (var (value, label) in metrics)
            {
                table.Cell().Border(0.5f).BorderColor(ReportTheme.GridGap).Background(Colors.White)
                    .PaddingVertical(12).PaddingHorizontal(6).AlignCenter().Column(cell =>
                    {
                        cell.Item().Text(value).FontFamily(ReportTheme.FontSans).FontSize(22)
                            .FontColor(ReportTheme.HeaderDark).Bold().AlignCenter();
                        cell.Item().PaddingTop(4).Text(label.ToUpperInvariant())
                            .FontFamily(ReportTheme.FontSans).FontSize(10).FontColor(ReportTheme.SecondaryText)
                            .AlignCenter();
                    });
            }
        });
    }

    public static void ConclusionBox(IContainer container, string body)
    {
        container.BorderLeft(3).BorderColor(ReportTheme.AccentBlue).Background(ReportTheme.ConclusionBg)
            .Padding(12).Column(col =>
            {
                col.Item().Text("CONCLUSION").FontFamily(ReportTheme.FontSans).FontSize(10)
                    .FontColor(ReportTheme.AccentBlue).Bold();
                col.Item().PaddingTop(6).Text(body).FontFamily(ReportTheme.FontSans).FontSize(12.5f)
                    .FontColor(ReportTheme.ConclusionBody).LineHeight(1.5f);
            });
    }

    public static void SubsectionHeading(IContainer container, string title) =>
        container.PaddingTop(10).PaddingBottom(4).BorderBottom(0.5f).BorderColor(ReportTheme.GridGap)
            .Text(title).FontFamily(ReportTheme.FontSans).FontSize(13).Medium().FontColor(ReportTheme.BodyText);

    public static void PipelineRow(IContainer container, IReadOnlyList<(string Number, string Name)> steps)
    {
        container.Row(row =>
        {
            for (var i = 0; i < steps.Count; i++)
            {
                if (i > 0)
                {
                    row.ConstantItem(14).AlignMiddle().AlignCenter().Text("›")
                        .FontFamily(ReportTheme.FontSans).FontSize(14).FontColor(ReportTheme.PipelineArrow);
                }

                var step = steps[i];
                row.RelativeItem().Border(0.5f).BorderColor(ReportTheme.Border).Background(ReportTheme.Surface)
                    .Padding(8).Column(box =>
                    {
                        box.Item().Text(step.Number.ToUpperInvariant())
                            .FontFamily(ReportTheme.FontSans).FontSize(9).FontColor(ReportTheme.FieldLabel);
                        box.Item().PaddingTop(4).Text(step.Name)
                            .FontFamily(ReportTheme.FontSans).FontSize(11).Medium().FontColor(ReportTheme.BodyText);
                    });
            }
        });
    }

    public static void ModelCard(
        IContainer container,
        ModelDefinition model,
        string endpoint,
        string notes)
    {
        container.PaddingTop(8).Column(card =>
        {
            card.Item().Background(ReportTheme.Surface).Padding(8).Row(header =>
            {
                header.RelativeItem().AlignMiddle().Text(model.DisplayName.ToUpperInvariant())
                    .FontFamily(ReportTheme.FontSans).FontSize(10).Bold().FontColor(ReportTheme.HeaderDark);
                header.ConstantItem(120).AlignMiddle().AlignRight()
                    .Background(ReportTheme.PillBg).PaddingHorizontal(8).PaddingVertical(3)
                    .Text(model.Architecture).FontFamily(ReportTheme.FontSans).FontSize(10)
                    .FontColor(ReportTheme.PillText);
            });

            card.Item().Border(0.5f).BorderColor(ReportTheme.Border).Padding(10).Column(body =>
            {
                body.Item().Row(r =>
                {
                    FieldCell(r.RelativeItem(), "Full identifier", model.Id);
                    FieldCell(r.RelativeItem(), "Task", model.Task);
                });
                body.Item().PaddingTop(8).Element(c => FieldCell(c, "Endpoint", endpoint, isUrl: true));
                body.Item().PaddingTop(8).Element(c => FieldCell(c, "Notes", notes));
            });
        });
    }

    private static void FieldCell(IContainer container, string label, string value, bool isUrl = false)
    {
        container.Column(col =>
        {
            col.Item().Text(label.ToUpperInvariant()).FontFamily(ReportTheme.FontSans).FontSize(10)
                .FontColor(ReportTheme.FieldLabel);
            col.Item().PaddingTop(2).Text(value)
                .FontFamily(ReportTheme.FontSans).FontSize(isUrl ? 11 : 12)
                .FontColor(isUrl ? ReportTheme.AccentBlue : ReportTheme.BodyText);
        });
    }

    public static void ResultsTable(
        IContainer container,
        ComparisonSummary summary,
        string? bestAccuracyModel,
        string? fastestModel)
    {
        container.Table(table =>
        {
            table.ColumnsDefinition(c =>
            {
                c.RelativeColumn(1.3f);
                c.RelativeColumn(1.4f);
                c.RelativeColumn(1.1f);
                c.RelativeColumn(0.8f);
                c.RelativeColumn(0.9f);
                c.RelativeColumn(1.4f);
            });

            table.Header(header =>
            {
                foreach (var h in new[] { "Model", "Prediction", "Confidence", "Latency", "Status", "Notes" })
                {
                    header.Cell().Background(ReportTheme.HeaderDark).Padding(6)
                        .Text(h.ToUpperInvariant()).FontFamily(ReportTheme.FontSans).FontSize(9)
                        .FontColor(ReportTheme.TableHeaderText);
                }
            });

            var rowIndex = 0;
            foreach (var result in summary.Results)
            {
                var bg = rowIndex % 2 == 0 ? Colors.White : ReportTheme.TableRowAlt;
                rowIndex++;

                table.Cell().Background(bg).Padding(6).Text(result.DisplayName)
                    .FontFamily(ReportTheme.FontSans).FontSize(11).FontColor(ReportTheme.BodyText);
                table.Cell().Background(bg).Padding(6).Element(c => PredictionCell(c, result));
                table.Cell().Background(bg).Padding(6).Element(c => TrafficLightConfidenceCell(c, result));
                table.Cell().Background(bg).Padding(6).Text(result.Success ? $"{result.LatencyMs} ms" : "N/A")
                    .FontFamily(ReportTheme.FontSans).FontSize(11);
                table.Cell().Background(bg).Padding(6).Element(c => StatusBadgeCell(c, result));
                table.Cell().Background(bg).Padding(6).Column(notesCol =>
                {
                    if (result.DisplayName == bestAccuracyModel)
                    {
                        notesCol.Item().Background(ReportTheme.AccentBlueLight).Padding(3)
                            .Text("Best accuracy").FontFamily(ReportTheme.FontSans).FontSize(9)
                            .FontColor(ReportTheme.BestAccuracyText);
                    }

                    if (result.DisplayName == fastestModel)
                    {
                        notesCol.Item().PaddingTop(2).Background(ReportTheme.PredictionBg).Padding(3)
                            .Text("Fastest").FontFamily(ReportTheme.FontSans).FontSize(9)
                            .FontColor(ReportTheme.FastestText);
                    }

                    var note = result.Success
                        ? (summary.AllAgree ? "Agrees with peers" : "See agreement")
                        : (result.ErrorMessage ?? "Failed");
                    notesCol.Item().PaddingTop(2).Text(ReportTheme.Truncate(note, 60))
                        .FontFamily(ReportTheme.FontSans).FontSize(9).FontColor(ReportTheme.SecondaryText);
                });
            }
        });
    }

    private static void TrafficLightConfidenceCell(IContainer container, ModelResult result)
    {
        if (!result.Success)
        {
            container.Text("N/A").FontFamily(ReportTheme.FontSans).FontSize(11)
                .FontColor(ReportTheme.SecondaryText);
            return;
        }

        var (fill, soft, glyph) = ReportTheme.TrafficLight(result.Confidence);
        var text = ReportTheme.FormatConfidence(result.Confidence);

        container.Background(soft).Padding(4).Row(row =>
        {
            row.ConstantItem(12).AlignMiddle().AlignCenter().Text(glyph)
                .FontFamily(ReportTheme.FontSans).FontSize(12).FontColor(fill).Bold();
            row.RelativeItem().PaddingLeft(4).AlignMiddle().Text(text)
                .FontFamily(ReportTheme.FontSans).FontSize(11).FontColor(ReportTheme.BodyText);
        });
    }

    private static void StatusBadgeCell(IContainer container, ModelResult result)
    {
        var status = string.IsNullOrEmpty(result.ModelStatus)
            ? (result.Success ? "Success" : "Failed")
            : result.ModelStatus;
        var (color, glyph, label) = ReportTheme.StatusBadge(status);

        container.Background(Colors.White).Border(0.5f).BorderColor(color).Padding(3).Row(row =>
        {
            row.ConstantItem(16).AlignMiddle().AlignCenter().Background(color).PaddingVertical(1)
                .Text(glyph).FontFamily(ReportTheme.FontSans).FontSize(9).Bold()
                .FontColor(Colors.White);
            row.RelativeItem().PaddingLeft(4).AlignMiddle().Text(label)
                .FontFamily(ReportTheme.FontSans).FontSize(10).FontColor(color);
        });
    }

    private static void PredictionCell(IContainer container, ModelResult result)
    {
        var label = result.Success ? (result.PredictedLabel ?? "N/A") : "FAILED";
        container.Background(ReportTheme.PredictionBg).Border(0.5f).BorderColor(ReportTheme.PredictionBg)
            .PaddingHorizontal(6).PaddingVertical(3)
            .Text(label).FontFamily(ReportTheme.FontMono).FontSize(10.5f).FontColor(ReportTheme.PredictionText);
    }

    public static void BarChartSection(
        IContainer container,
        string title,
        IReadOnlyList<BarChartEntry> entries,
        bool isLatency)
    {
        container.Column(col =>
        {
            col.Item().PaddingTop(10).Text(title).FontFamily(ReportTheme.FontSans).FontSize(12).Medium()
                .FontColor(ReportTheme.BodyText);
            foreach (var entry in entries)
            {
                col.Item().PaddingTop(6).Row(row =>
                {
                    row.ConstantItem(90).AlignMiddle().AlignRight().Text(entry.Label)
                        .FontFamily(ReportTheme.FontSans).FontSize(11).FontColor(ReportTheme.BodyText);
                    row.RelativeItem().PaddingLeft(8).Height(18).Background(ReportTheme.BarTrack)
                        .Row(barRow =>
                        {
                            if (entry.Fraction > 0)
                            {
                                barRow.RelativeItem((float)entry.Fraction).Height(18)
                                    .Background(entry.Color).AlignMiddle().AlignCenter()
                                    .Text(entry.DisplayValue).FontFamily(ReportTheme.FontSans).FontSize(10)
                                    .FontColor(Colors.White);
                            }

                            var remainder = 1f - (float)entry.Fraction;
                            if (remainder > 0.001f)
                            {
                                barRow.RelativeItem(remainder);
                            }
                        });
                });
            }
        });
    }

    public static void MonoBlock(IContainer container, string label, string content, bool uppercaseLabel = true)
    {
        container.Column(col =>
        {
            if (!string.IsNullOrEmpty(label))
            {
                col.Item().Text(uppercaseLabel ? label.ToUpperInvariant() : label)
                    .FontFamily(ReportTheme.FontSans).FontSize(9).FontColor(ReportTheme.FieldLabel);
                col.Item().PaddingTop(4);
            }

            col.Item().Background(ReportTheme.Surface).Border(0.5f).BorderColor(ReportTheme.Border)
                .Padding(8).Text(content).FontFamily(ReportTheme.FontMono).FontSize(10.5f)
                .FontColor(ReportTheme.MutedText).LineHeight(1.6f);
        });
    }

    public static void AnalysisBox(IContainer container, string label, string body, string? italicPhrase)
    {
        container.Border(0.5f).BorderColor(ReportTheme.AnalysisBorder).Background(ReportTheme.AnalysisBg)
            .Padding(12).Column(col =>
            {
                col.Item().Text(label.ToUpperInvariant()).FontFamily(ReportTheme.FontSans).FontSize(9)
                    .FontColor(ReportTheme.AccentBlue).Bold();
                col.Item().PaddingTop(8).Element(c => RenderAnalysisText(c, body, italicPhrase));
            });
    }

    private static void RenderAnalysisText(IContainer container, string body, string? italicPhrase)
    {
        var style = TextStyle.Default.FontFamily(ReportTheme.FontSans).FontSize(12.5f)
            .FontColor(ReportTheme.ConclusionBody).LineHeight(1.85f);

        if (string.IsNullOrWhiteSpace(italicPhrase) || !body.Contains(italicPhrase, StringComparison.Ordinal))
        {
            container.Text(body).Style(style);
            return;
        }

        var idx = body.IndexOf(italicPhrase, StringComparison.Ordinal);
        container.Text(text =>
        {
            if (idx > 0)
            {
                text.Span(body[..idx]).Style(style);
            }

            text.Span(italicPhrase).Style(style).Italic();
            var after = idx + italicPhrase.Length;
            if (after < body.Length)
            {
                text.Span(body[after..]).Style(style);
            }
        });
    }

    public static void RecommendationBox(IContainer container, string body, IEnumerable<string> modelNames)
    {
        container.Background(ReportTheme.HeaderDark).Padding(12).Column(col =>
        {
            col.Item().Text("FINAL RECOMMENDATION").FontFamily(ReportTheme.FontSans).FontSize(9)
                .FontColor(ReportTheme.RecLabel).Bold();
            col.Item().PaddingTop(8).Element(c => RenderRecommendationText(c, body, modelNames));
        });
    }

    private static void RenderRecommendationText(IContainer container, string body, IEnumerable<string> modelNames)
    {
        var baseStyle = TextStyle.Default.FontFamily(ReportTheme.FontSans).FontSize(12f)
            .FontColor(ReportTheme.RecBody).LineHeight(1.6f);
        var highlightStyle = baseStyle.FontColor(Colors.White).Bold();

        var names = modelNames.Where(n => !string.IsNullOrWhiteSpace(n)).Distinct().OrderByDescending(n => n.Length).ToList();
        if (names.Count == 0)
        {
            container.Text(body).Style(baseStyle);
            return;
        }

        container.Text(text =>
        {
            var remaining = body;
            while (remaining.Length > 0)
            {
                var earliest = -1;
                string? match = null;
                foreach (var name in names)
                {
                    var i = remaining.IndexOf(name, StringComparison.OrdinalIgnoreCase);
                    if (i >= 0 && (earliest < 0 || i < earliest))
                    {
                        earliest = i;
                        match = name;
                    }
                }

                if (earliest < 0 || match is null)
                {
                    text.Span(remaining).Style(baseStyle);
                    break;
                }

                if (earliest > 0)
                {
                    text.Span(remaining[..earliest]).Style(baseStyle);
                }

                text.Span(match).Style(highlightStyle);
                remaining = remaining[(earliest + match.Length)..];
            }
        });
    }

    public static void EnvironmentGrid(IContainer container, IReadOnlyList<(string Label, string Value)> fields)
    {
        container.Table(table =>
        {
            table.ColumnsDefinition(c =>
            {
                c.RelativeColumn();
                c.RelativeColumn();
            });

            for (var i = 0; i < fields.Count; i += 2)
            {
                EnvCell(table, fields[i]);
                if (i + 1 < fields.Count)
                {
                    EnvCell(table, fields[i + 1]);
                }
                else
                {
                    table.Cell();
                }
            }
        });
    }

    private static void EnvCell(TableDescriptor table, (string Label, string Value) field)
    {
        table.Cell().Padding(4).Column(col =>
        {
            col.Item().Text(field.Label.ToUpperInvariant()).FontFamily(ReportTheme.FontSans).FontSize(9.5f)
                .FontColor(ReportTheme.FieldLabel);
            col.Item().PaddingTop(2).Text(field.Value).FontFamily(ReportTheme.FontSans).FontSize(11)
                .FontColor(ReportTheme.BodyText);
        });
    }

    public static string FormatDuration(TimeSpan duration)
    {
        if (duration.TotalHours >= 1)
        {
            return $"{duration.Hours}h {duration.Minutes}m {duration.Seconds}s";
        }

        if (duration.TotalMinutes >= 1)
        {
            return $"{duration.Minutes}m {duration.Seconds}.{duration.Milliseconds:D3}s";
        }

        return $"{duration.TotalSeconds:F2}s";
    }

    public sealed record BarChartEntry(string Label, double Fraction, string DisplayValue, Color Color);

    public static void CoverPage(
        IContainer container,
        string projectName,
        string reportTitle,
        string subtitle,
        string author,
        string institution,
        string version,
        DateTime generatedAt,
        string confidentialityNote,
        IReadOnlyList<string> modelNames)
    {
        container.Background(ReportTheme.CoverGradientTop).Column(col =>
        {
            col.Item().Height(120);

            col.Item().PaddingHorizontal(ReportTheme.ContentPaddingHorizontal).Column(top =>
            {
                top.Item().Text(projectName.ToUpperInvariant())
                    .FontFamily(ReportTheme.FontSans).FontSize(11).FontColor(ReportTheme.CoverAccent)
                    .Bold().LetterSpacing(0.18f);
                top.Item().PaddingTop(8).Width(56).Height(3).Background(ReportTheme.CoverAccent);
                top.Item().PaddingTop(28).Text(reportTitle)
                    .FontFamily(ReportTheme.FontSerif).FontSize(34).FontColor(Colors.White);
                top.Item().PaddingTop(12).Text(subtitle)
                    .FontFamily(ReportTheme.FontSans).FontSize(14).FontColor(ReportTheme.HeaderSubtitle)
                    .LineHeight(1.4f);
            });

            col.Item().Height(50);

            col.Item().PaddingHorizontal(ReportTheme.ContentPaddingHorizontal).Column(meta =>
            {
                meta.Item().LineHorizontal(0.5f).LineColor(ReportTheme.HeaderSeparator);
                meta.Item().PaddingTop(20).Row(row =>
                {
                    CoverMetaCell(row, "Author / Team", string.IsNullOrWhiteSpace(author) ? "—" : author);
                    CoverMetaCell(row, "Institution", string.IsNullOrWhiteSpace(institution) ? "—" : institution);
                });
                meta.Item().PaddingTop(20).Row(row =>
                {
                    CoverMetaCell(row, "Version", string.IsNullOrWhiteSpace(version) ? "1.0.0" : version);
                    CoverMetaCell(row, "Generated", generatedAt.ToString("yyyy-MM-dd HH:mm"));
                });
                meta.Item().PaddingTop(20).Row(row =>
                {
                    CoverMetaCell(row, "Page count", ReportTheme.PageCount.ToString());
                    CoverMetaCell(row, "Models compared",
                        modelNames.Count == 0 ? "—" : string.Join(" / ", modelNames));
                });
            });

            col.Item().ExtendVertical();

            col.Item().PaddingHorizontal(ReportTheme.ContentPaddingHorizontal).PaddingBottom(40).Column(footer =>
            {
                footer.Item().LineHorizontal(0.5f).LineColor(ReportTheme.HeaderSeparator);
                footer.Item().PaddingTop(10).Row(row =>
                {
                    row.RelativeItem().Text(confidentialityNote)
                        .FontFamily(ReportTheme.FontSans).FontSize(9).FontColor(ReportTheme.HeaderSubtitle);
                    row.ConstantItem(70).AlignRight().Text("Page 1 / " + ReportTheme.PageCount)
                        .FontFamily(ReportTheme.FontSans).FontSize(9).FontColor(ReportTheme.HeaderSubtitle);
                });
            });
        });
    }

    private static void CoverMetaCell(RowDescriptor row, string label, string value)
    {
        row.RelativeItem().Column(c =>
        {
            c.Item().Text(label.ToUpperInvariant())
                .FontFamily(ReportTheme.FontSans).FontSize(9).FontColor(ReportTheme.HeaderMetaLabel)
                .LetterSpacing(0.12f);
            c.Item().PaddingTop(4).Text(value)
                .FontFamily(ReportTheme.FontSans).FontSize(13).FontColor(Colors.White);
        });
    }

    public static void ParallelSavingsCallout(
        IContainer container,
        long sequentialMs,
        long parallelMs,
        long savingsMs,
        double speedup)
    {
        var sequentialSeconds = sequentialMs / 1000.0;
        var parallelSeconds = parallelMs / 1000.0;
        var savingsSeconds = savingsMs / 1000.0;

        container.Background(ReportTheme.SavingsBg).Padding(12).Column(col =>
        {
            col.Item().Text("PARALLELISM").FontFamily(ReportTheme.FontSans).FontSize(9)
                .FontColor(ReportTheme.SavingsAccent).Bold().LetterSpacing(0.18f);

            col.Item().PaddingTop(8).Row(row =>
            {
                SavingsMetric(row, $"{savingsSeconds:F2}s", "Saved by parallel execution");
                SavingsMetric(row, $"{speedup:F2}×", "Speedup vs sequential");
                SavingsMetric(row, $"{parallelSeconds:F2}s", "Parallel wall-clock");
                SavingsMetric(row, $"{sequentialSeconds:F2}s", "Sequential estimate");
            });

            col.Item().PaddingTop(8).Text(text =>
            {
                var bodyStyle = TextStyle.Default.FontFamily(ReportTheme.FontSans).FontSize(11)
                    .FontColor(ReportTheme.SavingsBody).LineHeight(1.5f);
                var emphStyle = bodyStyle.FontColor(Colors.White).Bold();

                text.Span("Parallel execution via Task.WhenAll saved ").Style(bodyStyle);
                text.Span($"{savingsSeconds:F2} s").Style(emphStyle);
                text.Span($" vs a sequential run (sum of per-model latencies). The same three models took ").Style(bodyStyle);
                text.Span($"{parallelSeconds:F2} s").Style(emphStyle);
                text.Span(" wall-clock instead of ").Style(bodyStyle);
                text.Span($"{sequentialSeconds:F2} s").Style(emphStyle);
                text.Span($" — a {speedup:F2}× speedup attributable to Semantic Kernel parallel orchestration.").Style(bodyStyle);
            });
        });
    }

    private static void SavingsMetric(RowDescriptor row, string value, string label)
    {
        row.RelativeItem().Column(c =>
        {
            c.Item().Text(value).FontFamily(ReportTheme.FontSans).FontSize(20)
                .FontColor(Colors.White).Bold();
            c.Item().PaddingTop(2).Text(label.ToUpperInvariant())
                .FontFamily(ReportTheme.FontSans).FontSize(8).FontColor(ReportTheme.SavingsAccent)
                .LetterSpacing(0.12f);
        });
    }

    public static void ProbabilityTable(IContainer container, ComparisonSummary summary)
    {
        var modelsWithProbs = summary.Results
            .Where(r => r.Success && r.AllClassProbabilities is { Count: > 0 })
            .ToList();
        if (modelsWithProbs.Count == 0)
        {
            container.Text("Per-class probabilities are not available for this run.")
                .FontFamily(ReportTheme.FontSans).FontSize(10).Italic()
                .FontColor(ReportTheme.SecondaryText);
            return;
        }

        var allClasses = modelsWithProbs
            .SelectMany(r => r.AllClassProbabilities!.Keys)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        container.Table(table =>
        {
            table.ColumnsDefinition(c =>
            {
                c.RelativeColumn(1.4f);
                foreach (var _ in modelsWithProbs)
                {
                    c.RelativeColumn();
                }
            });

            table.Header(header =>
            {
                header.Cell().Background(ReportTheme.HeaderDark).Padding(6)
                    .Text("CLASS").FontFamily(ReportTheme.FontSans).FontSize(9)
                    .FontColor(ReportTheme.TableHeaderText);
                foreach (var m in modelsWithProbs)
                {
                    header.Cell().Background(ReportTheme.HeaderDark).Padding(6)
                        .Text(m.DisplayName.ToUpperInvariant())
                        .FontFamily(ReportTheme.FontSans).FontSize(9)
                        .FontColor(ReportTheme.TableHeaderText);
                }
            });

            var rowIndex = 0;
            foreach (var label in allClasses)
            {
                var bg = rowIndex % 2 == 0 ? Colors.White : ReportTheme.TableRowAlt;
                rowIndex++;

                table.Cell().Background(bg).Padding(6).Text(label)
                    .FontFamily(ReportTheme.FontSans).FontSize(11).FontColor(ReportTheme.BodyText);

                foreach (var m in modelsWithProbs)
                {
                    if (m.AllClassProbabilities!.TryGetValue(label, out var prob))
                    {
                        var pct = $"{prob * 100:F1}%";
                        var isTop = m.PredictedLabel != null &&
                                    string.Equals(m.PredictedLabel.Trim(), label, StringComparison.Ordinal);
                        var cell = table.Cell().Background(bg).Padding(6);
                        if (isTop)
                        {
                            cell.Row(row =>
                            {
                                row.RelativeItem().Text(pct).FontFamily(ReportTheme.FontSans).FontSize(11)
                                    .Bold().FontColor(ReportTheme.AccentBlue);
                                row.ConstantItem(12).AlignMiddle().Text("★")
                                    .FontFamily(ReportTheme.FontSans).FontSize(10)
                                    .FontColor(ReportTheme.AccentBlue);
                            });
                        }
                        else
                        {
                            cell.Text(pct).FontFamily(ReportTheme.FontSans).FontSize(11)
                                .FontColor(ReportTheme.MutedText);
                        }
                    }
                    else
                    {
                        table.Cell().Background(bg).Padding(6).Text("—")
                            .FontFamily(ReportTheme.FontSans).FontSize(11)
                            .FontColor(ReportTheme.SecondaryText);
                    }
                }
            }
        });
    }

    public static void EnsembleResultBox(IContainer container, EnsembleResult ensemble)
    {
        container.Background(ReportTheme.EnsembleBg).Padding(14).Column(col =>
        {
            col.Item().Text("ENSEMBLE VERDICT")
                .FontFamily(ReportTheme.FontSans).FontSize(9).Bold()
                .FontColor(ReportTheme.EnsembleAccent).LetterSpacing(0.18f);

            if (!ensemble.HasResult)
            {
                col.Item().PaddingTop(8).Text(ensemble.Method)
                    .FontFamily(ReportTheme.FontSans).FontSize(13).FontColor(Colors.White);
                return;
            }

            col.Item().PaddingTop(8).Row(row =>
            {
                row.RelativeItem().Column(left =>
                {
                    left.Item().Text(ensemble.Label ?? "N/A")
                        .FontFamily(ReportTheme.FontSerif).FontSize(26).Bold()
                        .FontColor(Colors.White);
                    left.Item().PaddingTop(4).Text(ensemble.Method)
                        .FontFamily(ReportTheme.FontSans).FontSize(11)
                        .FontColor(ReportTheme.EnsembleBody);
                });

                row.ConstantItem(140).Column(right =>
                {
                    if (ensemble.Confidence.HasValue)
                    {
                        right.Item().AlignRight().Text(ReportTheme.FormatConfidence(ensemble.Confidence))
                            .FontFamily(ReportTheme.FontSans).FontSize(22).Bold()
                            .FontColor(ReportTheme.EnsembleAccent);
                        right.Item().PaddingTop(2).AlignRight().Text("AGGREGATED CONFIDENCE")
                            .FontFamily(ReportTheme.FontSans).FontSize(8)
                            .FontColor(ReportTheme.EnsembleBody).LetterSpacing(0.14f);
                    }
                });
            });

            if (ensemble.AgreeingModels.Count > 0)
            {
                col.Item().PaddingTop(10).Text("Agreeing models: " + string.Join(", ", ensemble.AgreeingModels))
                    .FontFamily(ReportTheme.FontSans).FontSize(10)
                    .FontColor(ReportTheme.EnsembleBody);
            }
        });
    }

    public static void ModelArchitectureTable(
        IContainer container,
        IReadOnlyList<ModelDefinition> models)
    {
        container.Table(table =>
        {
            table.ColumnsDefinition(c =>
            {
                c.RelativeColumn(1.3f);
                c.RelativeColumn(1.5f);
                c.RelativeColumn(0.8f);
                c.RelativeColumn(1.6f);
                c.RelativeColumn(1.6f);
            });

            table.Header(header =>
            {
                foreach (var h in new[] { "Model", "Architecture", "Params", "Training data", "Intended task" })
                {
                    header.Cell().Background(ReportTheme.ArchTableHeader).Padding(6)
                        .Text(h.ToUpperInvariant()).FontFamily(ReportTheme.FontSans).FontSize(9)
                        .FontColor(ReportTheme.TableHeaderText);
                }
            });

            var rowIndex = 0;
            foreach (var m in models)
            {
                var bg = rowIndex % 2 == 0 ? Colors.White : ReportTheme.TableRowAlt;
                rowIndex++;

                table.Cell().Background(bg).Padding(6).Column(c =>
                {
                    c.Item().Text(m.DisplayName).FontFamily(ReportTheme.FontSans).FontSize(11).Bold()
                        .FontColor(ReportTheme.BodyText);
                    if (!string.IsNullOrWhiteSpace(m.LocalCheckpoint))
                    {
                        c.Item().PaddingTop(2).Text("Local: " + m.LocalCheckpoint)
                            .FontFamily(ReportTheme.FontSans).FontSize(9)
                            .FontColor(ReportTheme.SecondaryText);
                    }
                });
                table.Cell().Background(bg).Padding(6).Text(m.Architecture)
                    .FontFamily(ReportTheme.FontSans).FontSize(11).FontColor(ReportTheme.BodyText);
                table.Cell().Background(bg).Padding(6).Text(
                        string.IsNullOrWhiteSpace(m.Parameters) ? "—" : m.Parameters)
                    .FontFamily(ReportTheme.FontSans).FontSize(11).FontColor(ReportTheme.BodyText);
                table.Cell().Background(bg).Padding(6).Text(
                        string.IsNullOrWhiteSpace(m.TrainingDataset) ? "—" : m.TrainingDataset)
                    .FontFamily(ReportTheme.FontSans).FontSize(11).FontColor(ReportTheme.MutedText);
                table.Cell().Background(bg).Padding(6).Text(
                        string.IsNullOrWhiteSpace(m.ClinicalTask) ? "—" : m.ClinicalTask)
                    .FontFamily(ReportTheme.FontSans).FontSize(11).FontColor(ReportTheme.MutedText);
            }
        });
    }
}
