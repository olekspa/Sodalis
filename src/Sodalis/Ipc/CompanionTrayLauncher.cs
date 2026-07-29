using System.Diagnostics;
using Sodalis.Configuration;

namespace Sodalis.Ipc;

public sealed record CompanionLaunchResult(
    bool Ok,
    bool Started,
    string Message);

public sealed class CompanionTrayLauncher
{
    private readonly AppPaths _paths;
    private readonly CompanionPipeClient _client;
    private readonly SemaphoreSlim _launchGate = new(1, 1);

    public CompanionTrayLauncher(AppPaths paths, CompanionPipeClient client)
    {
        _paths = paths;
        _client = client;
    }

    public async Task<CompanionLaunchResult> EnsureRunningAsync(
        CancellationToken cancellationToken = default)
    {
        await _launchGate.WaitAsync(cancellationToken);
        try
        {
            if (await IsReachableAsync(cancellationToken))
            {
                return new CompanionLaunchResult(
                    true,
                    false,
                    "The Sodalis tray is already running.");
            }

            var executable = Path.Combine(_paths.ExecutableDirectory, "Sodalis.exe");
            if (!File.Exists(executable))
            {
                executable = Environment.ProcessPath
                    ?? throw new FileNotFoundException(
                        "Could not locate the Sodalis executable.");
            }

            using var process = Process.Start(
                new ProcessStartInfo
                {
                    FileName = executable,
                    WorkingDirectory = _paths.ExecutableDirectory,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    ArgumentList =
                    {
                        "tray",
                        "--background",
                    },
                });
            if (process is null)
            {
                return new CompanionLaunchResult(
                    false,
                    false,
                    "Windows did not start the Sodalis tray process.");
            }

            for (var attempt = 0; attempt < 20; attempt++)
            {
                await Task.Delay(150, cancellationToken);
                if (await IsReachableAsync(cancellationToken))
                {
                    return new CompanionLaunchResult(
                        true,
                        true,
                        "The Sodalis tray started and the suit-camera link is ready.");
                }
            }

            return new CompanionLaunchResult(
                false,
                true,
                "The Sodalis tray process started, but its suit-camera pipe did not become ready.");
        }
        finally
        {
            _launchGate.Release();
        }
    }

    private async Task<bool> IsReachableAsync(CancellationToken cancellationToken)
    {
        var response = await _client.SendAsync(
            new CompanionRequest(Guid.NewGuid().ToString("N"), "status"),
            cancellationToken);
        return response.Ok;
    }
}
