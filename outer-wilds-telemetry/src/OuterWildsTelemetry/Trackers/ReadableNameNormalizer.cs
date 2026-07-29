#nullable disable

using System.Text;

namespace OuterWildsTelemetry.Trackers;

internal static class ReadableNameNormalizer
{
    public static string Humanize(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var builder = new StringBuilder(value.Length + 8);
        var priorWasSeparator = true;
        for (var index = 0; index < value.Length; index++)
        {
            var current = value[index];
            if (current is '_' or '-' or '/' or '\\')
            {
                if (!priorWasSeparator)
                {
                    builder.Append(' ');
                }

                priorWasSeparator = true;
                continue;
            }

            if (index > 0
                && char.IsUpper(current)
                && !priorWasSeparator
                && char.IsLetterOrDigit(value[index - 1])
                && (char.IsLower(value[index - 1])
                    || (index + 1 < value.Length && char.IsLower(value[index + 1]))))
            {
                builder.Append(' ');
            }

            builder.Append(current);
            priorWasSeparator = char.IsWhiteSpace(current);
        }

        var result = string.Join(
            " ",
            builder.ToString()
                .Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));
        return result.Length > 96 ? result.Substring(0, 96) : result;
    }
}
