namespace Sodalis.Personality;

public static class TravelerParrotingDetector
{
    public static bool IsParroting(
        string? travelerTranscript,
        string? assistantTranscript)
    {
        var traveler = Words(travelerTranscript);
        var assistant = Words(assistantTranscript);
        if (traveler.Length < 4 || assistant.Length == 0)
        {
            return false;
        }

        if (ContainsSequence(assistant, traveler))
        {
            return true;
        }

        if (assistant.Length > traveler.Length + 3)
        {
            return false;
        }

        var travelerWords = traveler.ToHashSet(StringComparer.Ordinal);
        var shared = assistant.Count(travelerWords.Contains);
        return shared >= Math.Ceiling(traveler.Length * 0.8);
    }

    private static string[] Words(string? text) =>
        string.IsNullOrWhiteSpace(text)
            ? []
            : new string(
                    text.ToLowerInvariant()
                        .Select(character =>
                            char.IsLetterOrDigit(character) ? character : ' ')
                        .ToArray())
                .Split(
                    ' ',
                    StringSplitOptions.RemoveEmptyEntries
                        | StringSplitOptions.TrimEntries);

    private static bool ContainsSequence(
        IReadOnlyList<string> haystack,
        IReadOnlyList<string> needle)
    {
        if (needle.Count > haystack.Count)
        {
            return false;
        }

        for (var start = 0; start <= haystack.Count - needle.Count; start++)
        {
            var matches = true;
            for (var index = 0; index < needle.Count; index++)
            {
                if (!string.Equals(
                        haystack[start + index],
                        needle[index],
                        StringComparison.Ordinal))
                {
                    matches = false;
                    break;
                }
            }

            if (matches)
            {
                return true;
            }
        }

        return false;
    }
}
