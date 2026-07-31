using System.Text;
using System.Text.RegularExpressions;
using Sodalis.Configuration;

namespace Sodalis.Lore;

public enum HintLevel
{
    Observation,
}

public enum LoreDetail
{
    Brief,
    Rich,
    Deep,
    Complete,
}

public enum LoreRetrievalScope
{
    Mixed,
    DlcOnly,
    BaseGameOnly,
}

public sealed record LoreSection(
    string Heading,
    string Content,
    bool IsDlc,
    int StartLine,
    IReadOnlySet<string> Terms);

public sealed record LoreSearchResult(
    string Heading,
    string Excerpt,
    bool IsDlc,
    bool IsDiscovered,
    int StartLine,
    double Score);

public sealed partial class LoreIndex
{
    private static readonly IReadOnlyDictionary<string, string[]> Synonyms =
        new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["owlk"] = ["inhabitant", "stranger"],
            ["owlks"] = ["inhabitants", "stranger"],
            ["dream"] = ["simulation", "green", "flame", "artifact"],
            ["lantern"] = ["artifact", "projector"],
            ["stranger"] = ["ring", "inhabitants"],
            ["vault"] = ["reservoir", "seal", "prisoner"],
            ["slides"] = ["reels", "projector"],
            ["slide"] = ["reel", "projector"],
            ["matrix"] = ["simulation", "wireframe"],
            ["loop"] = ["ash", "twin", "project"],
        };

    private readonly IReadOnlyList<LoreSection> _sections;

    public LoreIndex(AppPaths paths)
    {
        if (!File.Exists(paths.LoreFile))
        {
            throw new FileNotFoundException("The Outer Wilds lore corpus was not found.", paths.LoreFile);
        }

        _sections = Parse(File.ReadAllLines(paths.LoreFile));
    }

    public LoreIndex(IEnumerable<string> lines)
    {
        _sections = Parse(lines.ToArray());
    }

    public IReadOnlyList<LoreSearchResult> Search(
        string query,
        HintLevel hintLevel,
        ExpeditionProgress progress,
        int maximumResults = 3,
        LoreDetail detail = LoreDetail.Brief,
        LoreRetrievalScope scope = LoreRetrievalScope.Mixed)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            throw new ArgumentException("A lore query is required.", nameof(query));
        }

        var terms = ExpandTerms(Tokenize(query));
        var discovered = progress.Discoveries
            .Select(static item => item.Section)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        return _sections
            .Select(section => new
            {
                Section = section,
                Score = Score(section, terms),
                Discovered = discovered.Contains(section.Heading),
            })
            .Where(candidate =>
                candidate.Score > 0
                && scope switch
                {
                    LoreRetrievalScope.DlcOnly => candidate.Section.IsDlc,
                    LoreRetrievalScope.BaseGameOnly => !candidate.Section.IsDlc,
                    _ => true,
                })
            .OrderByDescending(static candidate => candidate.Score)
            .ThenBy(static candidate => candidate.Section.StartLine)
            .Take(Math.Clamp(maximumResults, 1, 5))
            .Select(candidate => new LoreSearchResult(
                candidate.Section.Heading,
                BuildExcerpt(candidate.Section.Content, terms, hintLevel, detail),
                candidate.Section.IsDlc,
                candidate.Discovered,
                candidate.Section.StartLine,
                Math.Round(candidate.Score, 3)))
            .ToArray();
    }

    internal static IReadOnlyList<LoreSection> Parse(IReadOnlyList<string> lines)
    {
        var sections = new List<LoreSection>();
        var currentHeading = "INTRODUCTION";
        var currentStart = 1;
        var current = new StringBuilder();
        var isDlc = false;

        void Flush()
        {
            var content = current.ToString().Trim();
            if (content.Length == 0)
            {
                return;
            }

            var terms = Tokenize(currentHeading + " " + content).ToHashSet(StringComparer.OrdinalIgnoreCase);
            sections.Add(new LoreSection(currentHeading, content, isDlc, currentStart, terms));
            current.Clear();
        }

        for (var index = 0; index < lines.Count; index++)
        {
            var line = lines[index].Trim();
            if (IsHeading(line))
            {
                Flush();
                currentHeading = line;
                currentStart = index + 1;
                if (line.Contains("ECHOES OF THE EYE", StringComparison.OrdinalIgnoreCase)
                    || line.Equals("THE STRANGER", StringComparison.OrdinalIgnoreCase))
                {
                    isDlc = true;
                }

                continue;
            }

            if (!IsDivider(line))
            {
                current.AppendLine(lines[index]);
            }
        }

        Flush();
        return sections;
    }

    private static bool IsHeading(string line)
    {
        if (line.Length is < 3 or > 100 || IsDivider(line))
        {
            return false;
        }

        if (NumberedHeadingRegex().IsMatch(line)
            || StepHeadingRegex().IsMatch(line)
            || ForbiddenArchiveRegex().IsMatch(line))
        {
            return true;
        }

        var letters = line.Count(char.IsLetter);
        return letters >= 3
            && line.Where(char.IsLetter).All(char.IsUpper)
            && !line.EndsWith(':')
            && !line.StartsWith('[');
    }

    private static bool IsDivider(string line) =>
        line.Length >= 10 && line.All(static character => character is '=' or '-' or ' ');

    private static double Score(LoreSection section, IReadOnlySet<string> queryTerms)
    {
        var headingTerms = Tokenize(section.Heading).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var score = 0d;
        foreach (var term in queryTerms)
        {
            if (headingTerms.Contains(term))
            {
                score += 5;
            }

            if (section.Terms.Contains(term))
            {
                score += 1;
            }
        }

        if (queryTerms.Count > 0)
        {
            score /= Math.Sqrt(section.Terms.Count + 1);
        }

        return score;
    }

    private static string BuildExcerpt(
        string content,
        IReadOnlySet<string> terms,
        HintLevel hintLevel,
        LoreDetail detail)
    {
        _ = hintLevel;
        var limit = detail switch
        {
            LoreDetail.Brief => 420,
            LoreDetail.Rich => 900,
            LoreDetail.Deep => 1400,
            LoreDetail.Complete => 4000,
            _ => 420,
        };
        if (detail == LoreDetail.Complete)
        {
            var complete = WhitespaceRegex().Replace(content.Trim(), " ");
            if (complete.Length <= limit)
            {
                return complete;
            }

            var completeCutoff = complete.LastIndexOf(' ', limit);
            return complete[..Math.Max(1, completeCutoff)] + "â€¦";
        }

        var paragraphCount = detail switch
        {
            LoreDetail.Brief => 1,
            LoreDetail.Rich => 2,
            LoreDetail.Deep => 3,
            _ => 1,
        };

        var paragraphs = ParagraphRegex()
            .Split(content)
            .Select(static paragraph => WhitespaceRegex().Replace(paragraph.Trim(), " "))
            .Where(static paragraph => paragraph.Length > 0)
            .Select(paragraph => new
            {
                Text = paragraph,
                Score = terms.Count(term => paragraph.Contains(term, StringComparison.OrdinalIgnoreCase)),
            })
            .OrderByDescending(static paragraph => paragraph.Score)
            .ThenBy(paragraph => content.IndexOf(paragraph.Text, StringComparison.Ordinal))
            .ToArray();

        var selected = string.Join(
            " ",
            paragraphs.Take(paragraphCount).Select(static paragraph => paragraph.Text));
        if (string.IsNullOrWhiteSpace(selected))
        {
            selected = content;
        }

        if (selected.Length <= limit)
        {
            return selected;
        }

        var cutoff = selected.LastIndexOf(' ', limit);
        return selected[..Math.Max(1, cutoff)] + "…";
    }

    private static IReadOnlySet<string> ExpandTerms(IEnumerable<string> terms)
    {
        var expanded = new HashSet<string>(terms, StringComparer.OrdinalIgnoreCase);
        foreach (var term in expanded.ToArray())
        {
            if (Synonyms.TryGetValue(term, out var synonyms))
            {
                expanded.UnionWith(synonyms);
            }
        }

        return expanded;
    }

    private static IEnumerable<string> Tokenize(string input) =>
        TokenRegex()
            .Matches(input.ToLowerInvariant())
            .Select(static match => match.Value)
            .Where(static term => term.Length > 2 && !StopWords.Contains(term));

    private static readonly HashSet<string> StopWords =
    [
        "the", "and", "that", "this", "with", "from", "into", "what", "where",
        "when", "then", "they", "their", "there", "have", "does", "about", "through",
    ];

    [GeneratedRegex(@"^\d+\.\s+")]
    private static partial Regex NumberedHeadingRegex();

    [GeneratedRegex(@"^STEP\s+\d+\b")]
    private static partial Regex StepHeadingRegex();

    [GeneratedRegex(@"^FORBIDDEN ARCHIVE\s+\d+\b")]
    private static partial Regex ForbiddenArchiveRegex();

    [GeneratedRegex(@"[\p{L}\p{N}']+")]
    private static partial Regex TokenRegex();

    [GeneratedRegex(@"\r?\n\s*\r?\n")]
    private static partial Regex ParagraphRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();
}
