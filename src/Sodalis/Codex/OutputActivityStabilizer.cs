namespace Sodalis.Codex;

public sealed class OutputActivityStabilizer
{
    private readonly int _quietSamplesRequired;
    private int _quietSamples;
    private bool _active;

    public OutputActivityStabilizer(int quietSamplesRequired = 8)
    {
        if (quietSamplesRequired < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(quietSamplesRequired));
        }

        _quietSamplesRequired = quietSamplesRequired;
    }

    public bool Active => _active;

    public bool? Observe(bool sampleActive)
    {
        if (sampleActive)
        {
            _quietSamples = 0;
            if (_active)
            {
                return null;
            }

            _active = true;
            return true;
        }

        if (!_active)
        {
            return null;
        }

        _quietSamples++;
        if (_quietSamples < _quietSamplesRequired)
        {
            return null;
        }

        _quietSamples = 0;
        _active = false;
        return false;
    }

    public bool? Reset()
    {
        _quietSamples = 0;
        if (!_active)
        {
            return null;
        }

        _active = false;
        return false;
    }
}
