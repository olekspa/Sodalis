using System.Drawing;
using Sodalis.Analysis;

namespace Sodalis.Tests;

public sealed class SceneAnalyzerTests
{
    private readonly SceneAnalyzer _analyzer = new();

    [Fact]
    public void IdenticalFramesAreDuplicates()
    {
        using var first = SolidBitmap(Color.DarkOrange);
        using var second = SolidBitmap(Color.DarkOrange);
        var firstFingerprint = _analyzer.CreateFingerprint(first, DateTimeOffset.UtcNow);
        var secondFingerprint = _analyzer.CreateFingerprint(second, DateTimeOffset.UtcNow);

        var result = _analyzer.Compare(secondFingerprint, firstFingerprint);

        Assert.InRange(result.Difference, 0, 0.001);
        Assert.False(result.IsBlack);
    }

    [Fact]
    public void VeryDifferentFramesProduceMeaningfulDifference()
    {
        using var first = SolidBitmap(Color.DarkRed);
        using var second = SolidBitmap(Color.CornflowerBlue);
        var firstFingerprint = _analyzer.CreateFingerprint(first, DateTimeOffset.UtcNow);
        var secondFingerprint = _analyzer.CreateFingerprint(second, DateTimeOffset.UtcNow);

        var result = _analyzer.Compare(secondFingerprint, firstFingerprint);

        Assert.True(result.Difference > 0.50);
    }

    [Fact]
    public void BlackFrameIsRecognized()
    {
        using var black = SolidBitmap(Color.Black);
        var fingerprint = _analyzer.CreateFingerprint(black, DateTimeOffset.UtcNow);

        var result = _analyzer.Compare(fingerprint, reference: null);

        Assert.True(result.IsBlack);
    }

    private static Bitmap SolidBitmap(Color color)
    {
        var bitmap = new Bitmap(320, 180);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(color);
        return bitmap;
    }
}
