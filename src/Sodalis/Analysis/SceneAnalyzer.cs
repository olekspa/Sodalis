using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Sodalis.Models;

namespace Sodalis.Analysis;

public sealed record SceneFingerprint(
    byte[] Luma,
    double[] ColorHistogram,
    double[] EdgeHistogram,
    double MeanLuma,
    double LumaDeviation,
    DateTimeOffset CapturedAt);

public sealed record SceneComparison(
    double Difference,
    double PixelDifference,
    double ColorDifference,
    double EdgeDifference,
    bool IsBlack);

public sealed class SceneAnalyzer
{
    private const int FingerprintWidth = 32;
    private const int FingerprintHeight = 18;

    public SceneFingerprint CreateFingerprint(Bitmap source, DateTimeOffset capturedAt)
    {
        using var sample = new Bitmap(FingerprintWidth, FingerprintHeight, PixelFormat.Format24bppRgb);
        using (var graphics = Graphics.FromImage(sample))
        {
            graphics.CompositingMode = CompositingMode.SourceCopy;
            graphics.CompositingQuality = CompositingQuality.HighSpeed;
            graphics.InterpolationMode = InterpolationMode.Bilinear;
            graphics.SmoothingMode = SmoothingMode.None;
            graphics.PixelOffsetMode = PixelOffsetMode.HighSpeed;
            graphics.DrawImage(source, 0, 0, FingerprintWidth, FingerprintHeight);
        }

        var luma = new byte[FingerprintWidth * FingerprintHeight];
        var colorHistogram = new double[24];
        var edgeHistogram = new double[8];
        var data = sample.LockBits(
            new Rectangle(0, 0, sample.Width, sample.Height),
            ImageLockMode.ReadOnly,
            PixelFormat.Format24bppRgb);

        try
        {
            unsafe
            {
                var pointer = (byte*)data.Scan0;
                var sum = 0d;
                var sumSquares = 0d;

                for (var y = 0; y < FingerprintHeight; y++)
                {
                    var row = pointer + (y * data.Stride);
                    for (var x = 0; x < FingerprintWidth; x++)
                    {
                        var blue = row[(x * 3) + 0];
                        var green = row[(x * 3) + 1];
                        var red = row[(x * 3) + 2];
                        var value = (byte)Math.Clamp(
                            (int)Math.Round((0.2126 * red) + (0.7152 * green) + (0.0722 * blue)),
                            0,
                            255);
                        var index = (y * FingerprintWidth) + x;
                        luma[index] = value;
                        sum += value;
                        sumSquares += value * value;

                        colorHistogram[Math.Min(7, red / 32)]++;
                        colorHistogram[8 + Math.Min(7, green / 32)]++;
                        colorHistogram[16 + Math.Min(7, blue / 32)]++;
                    }
                }

                var pixelCount = FingerprintWidth * FingerprintHeight;
                var mean = sum / pixelCount;
                var variance = Math.Max(0, (sumSquares / pixelCount) - (mean * mean));
                BuildEdgeHistogram(luma, edgeHistogram);
                Normalize(colorHistogram);
                Normalize(edgeHistogram);
                return new SceneFingerprint(
                    luma,
                    colorHistogram,
                    edgeHistogram,
                    mean,
                    Math.Sqrt(variance),
                    capturedAt);
            }
        }
        finally
        {
            sample.UnlockBits(data);
        }
    }

    public SceneComparison Compare(SceneFingerprint current, SceneFingerprint? reference)
    {
        var isBlack = current.MeanLuma < 7 && current.LumaDeviation < 6;
        if (reference is null)
        {
            return new SceneComparison(isBlack ? 0 : 1, 1, 1, 1, isBlack);
        }

        var pixel = MeanAbsoluteDifference(current.Luma, reference.Luma) / 255d;
        var color = HistogramDistance(current.ColorHistogram, reference.ColorHistogram);
        var edge = HistogramDistance(current.EdgeHistogram, reference.EdgeHistogram);
        var raw = (pixel * 0.55) + (color * 0.30) + (edge * 0.15);
        var combined = Math.Clamp(1d - Math.Exp(-4.5d * raw), 0, 1);
        return new SceneComparison(combined, pixel, color, edge, isBlack);
    }

    private static void BuildEdgeHistogram(byte[] luma, double[] histogram)
    {
        for (var y = 1; y < FingerprintHeight - 1; y++)
        {
            for (var x = 1; x < FingerprintWidth - 1; x++)
            {
                var i = (y * FingerprintWidth) + x;
                var dx = luma[i + 1] - luma[i - 1];
                var dy = luma[i + FingerprintWidth] - luma[i - FingerprintWidth];
                var magnitude = Math.Sqrt((dx * dx) + (dy * dy));
                histogram[Math.Min(7, (int)(magnitude / 46d))]++;
            }
        }
    }

    private static double MeanAbsoluteDifference(byte[] left, byte[] right)
    {
        var total = 0d;
        for (var index = 0; index < left.Length; index++)
        {
            total += Math.Abs(left[index] - right[index]);
        }

        return total / left.Length;
    }

    private static double HistogramDistance(double[] left, double[] right)
    {
        var total = 0d;
        for (var index = 0; index < left.Length; index++)
        {
            total += Math.Abs(left[index] - right[index]);
        }

        return Math.Clamp(total / 2d, 0, 1);
    }

    private static void Normalize(double[] values)
    {
        var total = values.Sum();
        if (total <= 0)
        {
            return;
        }

        for (var index = 0; index < values.Length; index++)
        {
            values[index] /= total;
        }
    }
}
