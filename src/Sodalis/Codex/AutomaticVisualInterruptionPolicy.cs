namespace Sodalis.Codex;

public static class AutomaticVisualInterruptionPolicy
{
    public static bool ShouldProtect(
        bool responseReady,
        bool visualRequest,
        int transcriptWordCount,
        TimeSpan preparationTime,
        TimeSpan commitAfter)
    {
        if (visualRequest)
        {
            return false;
        }

        if (responseReady)
        {
            return true;
        }

        return preparationTime >= commitAfter
            && transcriptWordCount <= 3;
    }
}
