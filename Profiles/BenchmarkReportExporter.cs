using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WinPulseOptimizer;

internal sealed record BenchmarkReportMetric(string Label, string ValueA, string ValueB, string Delta, bool IsPositiveBetter = true, double? NumericDelta = null);

internal static class BenchmarkReportExporter
{
    internal static string FormatGameComparisonMarkdown(GameComparison comparison, bool english = false)
    {
        var a = comparison.A;
        var b = comparison.B;
        var sb = new StringBuilder();
        string title = english
            ? $"### WinPulse Pro · A/B Benchmark — `{a.Executable}.exe`"
            : $"### WinPulse Pro · Prueba A/B — `{a.Executable}.exe`";
        sb.AppendLine(title);

        if (!string.IsNullOrWhiteSpace(a.Scenario))
            sb.AppendLine(english ? $"- **Scene:** {a.Scenario}" : $"- **Escena:** {a.Scenario}");

        sb.AppendLine(english
            ? $"- **A (Baseline):** {a.Profile} ({a.Seconds} s · {a.CapturedAt:g})"
            : $"- **A (Referencia):** {a.Profile} ({a.Seconds} s · {a.CapturedAt:g})");
        if (b != null)
            sb.AppendLine(english
                ? $"- **B (Compare):** {b.Profile} ({b.Seconds} s · {b.CapturedAt:g})"
                : $"- **B (Comparación):** {b.Profile} ({b.Seconds} s · {b.CapturedAt:g})");

        sb.AppendLine();
        sb.AppendLine(english
            ? "| Metric | A | B | B − A |"
            : "| Métrica | A | B | B − A |");
        sb.AppendLine("| :--- | ---: | ---: | ---: |");

        foreach (var row in BuildGameMetrics(comparison, english))
            sb.AppendLine($"| {row.Label} | {row.ValueA} | {row.ValueB} | {row.Delta} |");

        return sb.ToString().TrimEnd();
    }

    internal static BenchmarkReportMetric[] BuildGameMetrics(GameComparison comparison, bool english = false)
    {
        var a = comparison.A;
        var b = comparison.B;
        var tempA = a.Temperature;
        var tempB = b?.Temperature;
        bool sameSensor = tempA != null && tempB != null &&
            string.Equals(tempA.Device, tempB.Device, StringComparison.OrdinalIgnoreCase);

        static BenchmarkReportMetric Make(string label, double? va, double? vb, int decimals, bool higherBetter, bool compare = true)
        {
            string Fmt(double? v) => v?.ToString($"F{decimals}", CultureInfo.CurrentCulture) ?? "—";
            double? diff = compare && va.HasValue && vb.HasValue ? vb.Value - va.Value : null;
            string delta = diff.HasValue ? (diff.Value > 0 ? "+" : "") + Fmt(diff) : "—";
            return new(label, Fmt(va), Fmt(vb), delta, higherBetter, diff);
        }

        return
        [
            Make(english ? "Average FPS" : "FPS medios", a.AverageFps, b?.AverageFps, 1, higherBetter: true),
            Make("1% low (FPS)", a.LowFps, b?.LowFps, 1, higherBetter: true),
            Make(english ? "Median frame time (ms)" : "Tiempo mediano (ms)", a.MedianMs, b?.MedianMs, 2, higherBetter: false),
            Make(english ? "p95 frame time (ms)" : "Tiempo p95 (ms)", a.P95Ms, b?.P95Ms, 2, higherBetter: false),
            Make(english ? "p99 frame time (ms)" : "Tiempo p99 (ms)", a.P99Ms, b?.P99Ms, 2, higherBetter: false),
            Make(english ? "GPU avg temp (°C)" : "GPU · temp. media (°C)", tempA?.AverageC, tempB?.AverageC, 1, higherBetter: false, compare: sameSensor),
            Make(english ? "GPU max temp (°C)" : "GPU · temp. máx. (°C)", tempA?.MaximumC, tempB?.MaximumC, 1, higherBetter: false, compare: sameSensor),
            Make(english ? "Frames captured" : "Fotogramas medidos", a.Frames, b?.Frames, 0, higherBetter: true, compare: false)
        ];
    }

    internal static void SaveGameComparisonPng(GameComparison comparison, string filePath, bool english = false)
    {
        const int width = 980;
        var metrics = BuildGameMetrics(comparison, english);
        const int headerHeight = 148;
        const int tableHeaderHeight = 40;
        const int rowHeight = 44;
        const int footerHeight = 54;
        int height = headerHeight + tableHeaderHeight + (metrics.Length * rowHeight) + footerHeight;

        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            var bg = BrushFromHex("#0D1117");
            var card = BrushFromHex("#161B22");
            var rowAlt = BrushFromHex("#1C2330");
            var border = BrushFromHex("#2B3544");
            var accent = BrushFromHex("#4CC2FF");
            var text = BrushFromHex("#F0F6FC");
            var muted = BrushFromHex("#9BA8B8");
            var good = BrushFromHex("#3FB950");
            var warn = BrushFromHex("#F85149");

            var typeface = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
            var typefaceBold = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
            var mono = new Typeface(new FontFamily("Cascadia Mono, Consolas"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

            dc.DrawRectangle(bg, null, new Rect(0, 0, width, height));
            dc.DrawRoundedRectangle(card, new Pen(border, 1.5), new Rect(20, 20, width - 40, height - 40), 14, 14);

            // Header bar
            dc.DrawText(MakeText("WINPULSE PRO  ·  " + (english ? "A/B BENCHMARK REPORT" : "INFORME DE PRUEBA A/B"), mono, 12, accent), new Point(46, 42));
            dc.DrawText(MakeText($"{comparison.A.Executable}.exe", typefaceBold, 28, text), new Point(46, 62));

            string sceneLine = string.IsNullOrWhiteSpace(comparison.A.Scenario)
                ? $"{comparison.A.Seconds} s · {comparison.A.CapturedAt:g}"
                : $"{comparison.A.Scenario}  ·  {comparison.A.Seconds} s · {comparison.A.CapturedAt:g}";
            dc.DrawText(MakeText(sceneLine, typeface, 13, muted), new Point(46, 102));

            string profileSummary = comparison.B == null
                ? $"A: {comparison.A.Profile}"
                : $"A: {comparison.A.Profile}   →   B: {comparison.B.Profile}";
            dc.DrawText(MakeText(profileSummary, typefaceBold, 13, text), new Point(46, 122));

            // Table header
            double tableLeft = 42;
            double tableWidth = width - 84;
            double y = headerHeight;
            dc.DrawRectangle(rowAlt, null, new Rect(tableLeft, y, tableWidth, tableHeaderHeight));
            dc.DrawText(MakeText(english ? "Metric" : "Métrica", typefaceBold, 13, muted), new Point(tableLeft + 16, y + 11));
            dc.DrawText(MakeText(english ? "A · Baseline" : "A · Referencia", typefaceBold, 13, muted), new Point(tableLeft + 390, y + 11));
            dc.DrawText(MakeText(english ? "B · Compare" : "B · Comparación", typefaceBold, 13, muted), new Point(tableLeft + 560, y + 11));
            dc.DrawText(MakeText("B − A", typefaceBold, 13, muted), new Point(tableLeft + 740, y + 11));
            y += tableHeaderHeight;

            for (int i = 0; i < metrics.Length; i++)
            {
                var row = metrics[i];
                if (i % 2 == 1)
                    dc.DrawRectangle(BrushFromHex("#19202B"), null, new Rect(tableLeft, y, tableWidth, rowHeight));
                dc.DrawLine(new Pen(border, 0.8), new Point(tableLeft, y + rowHeight), new Point(tableLeft + tableWidth, y + rowHeight));

                dc.DrawText(MakeText(row.Label, typeface, 14, text), new Point(tableLeft + 16, y + 12));
                dc.DrawText(MakeText(row.ValueA, mono, 14, text), new Point(tableLeft + 390, y + 12));
                dc.DrawText(MakeText(row.ValueB, mono, 14, text), new Point(tableLeft + 560, y + 12));

                Brush deltaBrush = muted;
                if (row.NumericDelta.HasValue && Math.Abs(row.NumericDelta.Value) > 0.0001)
                {
                    bool improved = row.IsPositiveBetter ? row.NumericDelta.Value > 0 : row.NumericDelta.Value < 0;
                    deltaBrush = improved ? good : warn;
                }
                dc.DrawText(MakeText(row.Delta, mono, 14, deltaBrush), new Point(tableLeft + 740, y + 12));
                y += rowHeight;
            }

            string footer = english
                ? "Generated locally by WinPulse Pro · PresentMon frame times (1% low = slowest 1% average)"
                : "Generado en local por WinPulse Pro · PresentMon (1 % low = promedio del 1 % más lento)";
            dc.DrawText(MakeText(footer, typeface, 11.5, muted), new Point(46, height - 42));
        }

        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(filePath);
        encoder.Save(stream);
    }

    private static SolidColorBrush BrushFromHex(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }

    private static FormattedText MakeText(string value, Typeface typeface, double size, Brush brush) =>
        new(value, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, size, brush, 1.0);
}
