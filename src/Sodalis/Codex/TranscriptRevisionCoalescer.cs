using System.Security.Cryptography;
using System.Text;

namespace Sodalis.Codex;

public sealed record TranscriptRevision(
    string UtteranceId,
    string Text,
    string TextHash,
    int Revision,
    bool ReplacedPrevious,
    bool Duplicate);

public sealed class TranscriptRevisionCoalescer
{
    private static readonly TimeSpan RevisionWindow = TimeSpan.FromSeconds(3);
    private readonly object _gate = new();
    private string? _utteranceId;
    private string? _text;
    private DateTimeOffset _observedAt;
    private int _revision;

    public TranscriptRevision Observe(string text, DateTimeOffset now)
    {
        text = Normalize(text);
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        lock (_gate)
        {
            var withinWindow = _text is not null
                && now - _observedAt <= RevisionWindow;
            var duplicate = withinWindow
                && string.Equals(_text, text, StringComparison.OrdinalIgnoreCase);
            var replaces = withinWindow
                && !duplicate
                && (text.StartsWith(
                        _text!,
                        StringComparison.OrdinalIgnoreCase)
                    || _text!.StartsWith(
                        text,
                        StringComparison.OrdinalIgnoreCase));

            if (!duplicate && !replaces)
            {
                _utteranceId = Guid.NewGuid().ToString("N");
                _revision = 0;
            }
            else if (replaces)
            {
                _revision++;
            }

            _text = duplicate ? _text : text;
            _observedAt = now;
            return new TranscriptRevision(
                _utteranceId ??= Guid.NewGuid().ToString("N"),
                _text!,
                Hash(_text!),
                _revision,
                replaces,
                duplicate);
        }
    }

    public void Reset()
    {
        lock (_gate)
        {
            _utteranceId = null;
            _text = null;
            _observedAt = default;
            _revision = 0;
        }
    }

    private static string Normalize(string value) =>
        string.Join(
            " ",
            value.Trim().Split(
                [' ', '\r', '\n', '\t'],
                StringSplitOptions.RemoveEmptyEntries));

    private static string Hash(string text) =>
        Convert.ToHexString(
                SHA256.HashData(Encoding.UTF8.GetBytes(text)))
            [..16]
            .ToLowerInvariant();
}
