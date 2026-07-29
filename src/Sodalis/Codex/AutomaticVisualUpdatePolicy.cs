namespace Sodalis.Codex;

public static class AutomaticVisualUpdatePolicy
{
    public static bool ShouldGenerate(
        double sceneConfidence,
        double minimumSceneConfidence) =>
        !double.IsNaN(sceneConfidence)
        && sceneConfidence >= minimumSceneConfidence;
}
