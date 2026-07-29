namespace Sodalis.Codex;

public static class InvestigationFillerPriorityPolicy
{
    public static bool ShouldStartFromProvisionalTranscript(
        bool provisionalMuteActive,
        string transcript,
        bool fillerAlreadyInProgress) =>
        provisionalMuteActive
        && !fillerAlreadyInProgress
        && VisualRequestDetector.IsInvestigationRequest(transcript);
}
