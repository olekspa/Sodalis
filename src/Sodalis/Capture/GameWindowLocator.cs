using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Sodalis.Configuration;

namespace Sodalis.Capture;

public sealed class GameWindowLocator
{
    private readonly AppSettings _settings;

    public GameWindowLocator(AppSettings settings)
    {
        _settings = settings;
    }

    public GameWindow? Find()
    {
        var candidates = new List<GameWindow>();
        EnumWindows(
            (handle, parameter) =>
            {
                if (handle == 0 || !IsWindow(handle))
                {
                    return true;
                }

                _ = GetWindowThreadProcessId(handle, out var processId);
                if (processId == 0)
                {
                    return true;
                }

                try
                {
                    using var process = Process.GetProcessById((int)processId);
                    var title = GetTitle(handle);
                    candidates.Add(
                        new GameWindow(
                            handle,
                            processId,
                            process.ProcessName,
                            title,
                            IsIconic(handle),
                            IsWindowVisible(handle)));
                }
                catch (ArgumentException)
                {
                    // The process exited while windows were being enumerated.
                }
                catch (InvalidOperationException)
                {
                    // Access to a process can fail transiently during startup or shutdown.
                }

                _ = parameter;
                return true;
            },
            0);

        return SelectBestCandidate(candidates, _settings)
            ?? FindFromConfiguredProcesses();
    }

    private GameWindow? FindFromConfiguredProcesses()
    {
        foreach (var configured in _settings.GameProcessNames)
        {
            var processName = Path.GetFileNameWithoutExtension(configured);
            foreach (var process in Process.GetProcessesByName(processName))
            {
                using (process)
                {
                    try
                    {
                        var handle = process.MainWindowHandle;
                        if (handle == 0 || process.HasExited)
                        {
                            continue;
                        }

                        return new GameWindow(
                            handle,
                            (uint)process.Id,
                            process.ProcessName,
                            process.MainWindowTitle,
                            IsIconic(handle),
                            IsWindowVisible(handle));
                    }
                    catch (InvalidOperationException)
                    {
                        // The process exited while the fallback was inspecting it.
                    }
                }
            }
        }

        return null;
    }

    public static GameWindow? SelectBestCandidate(
        IEnumerable<GameWindow> candidates,
        AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(settings);

        return candidates
            .Where(candidate => IsConfiguredGameProcess(
                candidate.ProcessName,
                settings.GameProcessNames))
            .OrderByDescending(static candidate => candidate.IsVisible && !candidate.IsMinimized)
            .ThenByDescending(candidate =>
                !string.IsNullOrWhiteSpace(settings.GameWindowTitleContains)
                && candidate.Title.Contains(
                    settings.GameWindowTitleContains,
                    StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(static candidate => candidate.Title.Length)
            .FirstOrDefault();
    }

    public static bool IsConfiguredGameProcess(
        string processName,
        IEnumerable<string> configuredProcessNames)
    {
        ArgumentNullException.ThrowIfNull(configuredProcessNames);

        return configuredProcessNames.Any(
            configured => string.Equals(
                Path.GetFileNameWithoutExtension(configured),
                processName,
                StringComparison.OrdinalIgnoreCase));
    }

    private static string GetTitle(nint handle)
    {
        var length = GetWindowTextLength(handle);
        if (length <= 0)
        {
            return string.Empty;
        }

        var builder = new StringBuilder(length + 1);
        _ = GetWindowText(handle, builder, builder.Capacity);
        return builder.ToString();
    }

    private delegate bool EnumWindowsProc(nint handle, nint parameter);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(EnumWindowsProc callback, nint parameter);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindow(nint handle);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(nint handle);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsIconic(nint handle);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int GetWindowText(nint handle, StringBuilder text, int maximumCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextLength(nint handle);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint handle, out uint processId);
}
