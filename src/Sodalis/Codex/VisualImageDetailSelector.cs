using System.Text.RegularExpressions;

namespace Sodalis.Codex;

public static partial class VisualImageDetailSelector
{
    public static string ForAutomaticTurn() => "high";

    public static string ForAutomaticTurn(double sceneConfidence) =>
        "high";

    public static string ForStartupTurn() => "high";

    public static string ForTravelerRequest(string transcript) => "high";

    [GeneratedRegex(
        @"\b(?:read|text|writing|translate|letters?|words?|sign|screen|display|"
        + @"symbol|glyph|code|ship\s+log|mural|reel|slide|projection|diagram|"
        + @"interface|panel|button|map|portrait|inscription)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FineDetailRequest();
}
