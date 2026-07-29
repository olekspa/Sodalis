using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Text.Json;
using Sodalis.Configuration;
using Sodalis.Diagnostics;
using Sodalis.Models;

namespace Sodalis.Storage;

public sealed class FrameStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    private readonly AppPaths _paths;
    private readonly AppSettings _settings;
    private readonly object _sync = new();

    public FrameStore(AppPaths paths, AppSettings settings)
    {
        _paths = paths;
        _settings = settings;
    }

    public StoredFrame Save(CapturedFrame capture, double confidence, bool isBlack, string trigger)
    {
        _paths.EnsureRuntimeDirectories();
        var safeTrigger = string.Concat(trigger.Where(static ch => char.IsLetterOrDigit(ch) || ch == '-'));
        if (string.IsNullOrWhiteSpace(safeTrigger))
        {
            safeTrigger = "capture";
        }

        var fileName = $"{capture.CapturedAt:yyyyMMdd-HHmmss-fff}-{safeTrigger}.jpg";
        var path = Path.Combine(_paths.FrameDirectory, fileName);

        using var resized = Resize(capture.Bitmap, _settings.MaximumLongEdgePixels);
        SaveJpeg(resized, path, _settings.JpegQuality);

        var result = new StoredFrame(
            path,
            capture.CapturedAt,
            capture.WindowTitle,
            capture.Backend,
            resized.Width,
            resized.Height,
            confidence,
            isBlack,
            trigger);

        lock (_sync)
        {
            Prune();
        }

        return result;
    }

    public StoredFrame? GetLatest()
    {
        if (!Directory.Exists(_paths.FrameDirectory))
        {
            return null;
        }

        var file = new DirectoryInfo(_paths.FrameDirectory)
            .EnumerateFiles("*.jpg")
            .OrderByDescending(static item => item.LastWriteTimeUtc)
            .FirstOrDefault();
        if (file is null)
        {
            return null;
        }

        using var image = Image.FromFile(file.FullName);
        return new StoredFrame(
            file.FullName,
            file.LastWriteTimeUtc,
            "Unknown",
            "Stored",
            image.Width,
            image.Height,
            0,
            false,
            "stored");
    }

    public DeliveredVisualEvidence? PreserveDelivered(
        StoredFrame frame,
        string sessionId,
        string turnId,
        string kind)
    {
        if (!File.Exists(frame.Path))
        {
            return null;
        }

        _paths.EnsureRuntimeDirectories();
        var safeSession = SafeFilePart(sessionId);
        var safeTurn = SafeFilePart(turnId);
        var safeKind = SafeFilePart(kind);
        var fileName =
            $"{frame.CapturedAt:yyyyMMdd-HHmmss-fff}-{safeSession}-{safeTurn}-{safeKind}.jpg";
        var path = Path.Combine(_paths.DeliveredFrameDirectory, fileName);
        var evidence = new DeliveredVisualEvidence(
            fileName,
            kind,
            frame.CapturedAt,
            frame.SceneConfidence);

        lock (_sync)
        {
            File.Copy(frame.Path, path, overwrite: true);
            File.WriteAllText(
                Path.ChangeExtension(path, ".json"),
                JsonSerializer.Serialize(evidence, JsonOptions));
            PruneDelivered();
        }

        return evidence;
    }

    private void Prune()
    {
        var cutoff = DateTime.UtcNow.AddMinutes(-_settings.FrameTtlMinutes);
        var files = new DirectoryInfo(_paths.FrameDirectory)
            .EnumerateFiles("*.jpg")
            .OrderByDescending(static item => item.LastWriteTimeUtc)
            .ToArray();

        foreach (var file in files.Skip(_settings.RingBufferSize)
                     .Concat(files.Where(file => file.LastWriteTimeUtc < cutoff))
                     .DistinctBy(static item => item.FullName))
        {
            try
            {
                file.Delete();
            }
            catch (IOException)
            {
                // A tool may be reading this frame. It will be pruned on a later pass.
            }
        }
    }

    private void PruneDelivered()
    {
        var cutoff = DateTime.UtcNow.AddMinutes(
            -_settings.DeliveredFrameTtlMinutes);
        var images = new DirectoryInfo(_paths.DeliveredFrameDirectory)
            .EnumerateFiles("*.jpg")
            .OrderByDescending(static item => item.LastWriteTimeUtc)
            .ToArray();
        foreach (var image in images.Skip(_settings.DeliveredFrameRetentionCount)
                     .Concat(images.Where(image => image.LastWriteTimeUtc < cutoff))
                     .DistinctBy(static item => item.FullName))
        {
            DeleteIfPossible(image.FullName);
            DeleteIfPossible(Path.ChangeExtension(image.FullName, ".json"));
        }
    }

    private static string SafeFilePart(string value)
    {
        var safe = string.Concat(
            value.Where(static ch => char.IsLetterOrDigit(ch) || ch == '-'));
        return string.IsNullOrWhiteSpace(safe) ? "unknown" : safe;
    }

    private static void DeleteIfPossible(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
        }
    }

    private static Bitmap Resize(Bitmap source, int maximumLongEdge)
    {
        var scale = Math.Min(1d, maximumLongEdge / (double)Math.Max(source.Width, source.Height));
        var width = Math.Max(1, (int)Math.Round(source.Width * scale));
        var height = Math.Max(1, (int)Math.Round(source.Height * scale));
        var resized = new Bitmap(width, height, PixelFormat.Format24bppRgb);
        using var graphics = Graphics.FromImage(resized);
        graphics.CompositingMode = CompositingMode.SourceCopy;
        graphics.CompositingQuality = CompositingQuality.HighQuality;
        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        graphics.SmoothingMode = SmoothingMode.HighQuality;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        graphics.DrawImage(source, 0, 0, width, height);
        return resized;
    }

    private static void SaveJpeg(Bitmap bitmap, string path, int quality)
    {
        var codec = ImageCodecInfo.GetImageEncoders()
            .Single(static encoder => encoder.FormatID == ImageFormat.Jpeg.Guid);
        using var parameters = new EncoderParameters(1);
        parameters.Param[0] = new EncoderParameter(
            System.Drawing.Imaging.Encoder.Quality,
            (long)quality);
        bitmap.Save(path, codec, parameters);
    }
}
