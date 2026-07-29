using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Sodalis.Configuration;
using Sodalis.Models;

namespace Sodalis.Capture;

public static class VisualFrameCropper
{
    public static CapturedFrame Apply(
        CapturedFrame capture,
        AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(capture);
        ArgumentNullException.ThrowIfNull(settings);

        if (!settings.VisualCenterCropEnabled
            || (settings.VisualCenterCropWidthRatio >= 0.999
                && settings.VisualCenterCropHeightRatio >= 0.999))
        {
            return capture;
        }

        var width = Math.Max(
            1,
            (int)Math.Round(
                capture.Bitmap.Width * settings.VisualCenterCropWidthRatio));
        var height = Math.Max(
            1,
            (int)Math.Round(
                capture.Bitmap.Height * settings.VisualCenterCropHeightRatio));
        var left = Math.Max(0, (capture.Bitmap.Width - width) / 2);
        var top = Math.Max(0, (capture.Bitmap.Height - height) / 2);
        var focused = new Bitmap(width, height, PixelFormat.Format24bppRgb);
        using (var graphics = Graphics.FromImage(focused))
        {
            graphics.CompositingMode = CompositingMode.SourceCopy;
            graphics.CompositingQuality = CompositingQuality.HighSpeed;
            graphics.InterpolationMode = InterpolationMode.Bilinear;
            graphics.SmoothingMode = SmoothingMode.None;
            graphics.PixelOffsetMode = PixelOffsetMode.HighSpeed;
            graphics.DrawImage(
                capture.Bitmap,
                new Rectangle(0, 0, width, height),
                new Rectangle(left, top, width, height),
                GraphicsUnit.Pixel);
        }

        capture.Dispose();
        return new CapturedFrame(
            focused,
            capture.CapturedAt,
            capture.WindowHandle,
            capture.WindowTitle,
            capture.Backend + " + center crop");
    }
}
