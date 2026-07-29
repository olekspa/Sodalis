using System.Drawing;
using Sodalis.Capture;
using Sodalis.Configuration;
using Sodalis.Models;

namespace Sodalis.Tests;

public sealed class VisualFrameCropperTests
{
    [Fact]
    public void CenterCropRemovesHudEdgesAndPreservesCenter()
    {
        var source = new Bitmap(1000, 500);
        using (var graphics = Graphics.FromImage(source))
        {
            graphics.Clear(Color.Red);
            graphics.FillRectangle(Brushes.Lime, 220, 55, 560, 390);
        }

        var capture = new CapturedFrame(
            source,
            DateTimeOffset.UtcNow,
            1,
            "Outer Wilds",
            "test");
        using var cropped = VisualFrameCropper.Apply(
            capture,
            new AppSettings
            {
                VisualCenterCropEnabled = true,
                VisualCenterCropWidthRatio = 0.56,
                VisualCenterCropHeightRatio = 0.78,
            });

        Assert.Equal(560, cropped.Bitmap.Width);
        Assert.Equal(390, cropped.Bitmap.Height);
        Assert.Equal(Color.FromArgb(0, 255, 0), cropped.Bitmap.GetPixel(0, 0));
        Assert.Equal(Color.FromArgb(0, 255, 0), cropped.Bitmap.GetPixel(559, 389));
        Assert.Contains("center crop", cropped.Backend);
    }

    [Fact]
    public void DisabledCropReturnsOriginalCapture()
    {
        using var capture = new CapturedFrame(
            new Bitmap(320, 180),
            DateTimeOffset.UtcNow,
            1,
            "Outer Wilds",
            "test");

        var result = VisualFrameCropper.Apply(
            capture,
            new AppSettings { VisualCenterCropEnabled = false });

        Assert.Same(capture, result);
    }
}
