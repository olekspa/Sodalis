namespace Sodalis.Codex;

public static class InvestigationAudioCompletionPolicy
{
    public static bool ShouldEndProtection(
        VoiceFloorOwner owner,
        bool fillerOwnsFloor,
        bool staleSpeechDrained,
        string? completedAudioId,
        string? floorCorrelationId) =>
        owner == VoiceFloorOwner.Investigation
        && !fillerOwnsFloor
        && !staleSpeechDrained
        && !string.IsNullOrWhiteSpace(completedAudioId)
        && string.Equals(
            completedAudioId,
            floorCorrelationId,
            StringComparison.Ordinal);
}
