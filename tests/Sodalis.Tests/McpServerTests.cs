using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Sodalis.Configuration;
using Sodalis.Ipc;
using Sodalis.Lore;
using Sodalis.Mcp;

namespace Sodalis.Tests;

public sealed class McpServerTests
{
    [Fact]
    public void RepositoryPluginUsesPortableMcpLauncher()
    {
        var paths = new AppPaths();
        var config = File.ReadAllText(
            Path.Combine(paths.ProjectDirectory, "plugins", "sodalis", ".mcp.json"));

        Assert.Contains("${pluginDir}/scripts/launch-mcp.ps1", config);
        Assert.DoesNotContain(paths.ProjectDirectory, config);
    }

    [Fact]
    public async Task ToolImplementationCanReachManuallyStartedTray()
    {
        var status = await SodalisTools.VisualStatusAsync(new CompanionPipeClient());

        Assert.True(
            status.Contains("gameFound", StringComparison.Ordinal)
            || status.Contains("tray is not running", StringComparison.OrdinalIgnoreCase));
    }

    [Fact(Timeout = 30_000)]
    public async Task StdioServerAdvertisesCompanionTools()
    {
        var executable =
            Environment.GetEnvironmentVariable("SODALIS_MCP_TEST_EXECUTABLE")
            ?? Path.Combine(AppContext.BaseDirectory, "Sodalis.exe");
        Assert.True(File.Exists(executable), $"Expected app host at {executable}");

        var transport = new StdioClientTransport(
            new StdioClientTransportOptions
            {
                Name = "Sodalis test",
                Command = executable,
                Arguments = ["mcp"],
                ShutdownTimeout = TimeSpan.FromSeconds(3),
            });
        await using var client = await McpClient.CreateAsync(transport);

        var tools = await client.ListToolsAsync();
        var names = tools.Select(static tool => tool.Name).ToHashSet(StringComparer.Ordinal);

        Assert.DoesNotContain("look_at_game", names);
        Assert.DoesNotContain("await_visual_event", names);
        Assert.Contains("visual_status", names);
        Assert.Contains("start_expedition", names);
        Assert.Contains("stop_expedition", names);
        Assert.Contains("start_visual_companion", names);
        Assert.Contains("consult_expedition_notes", names);
        Assert.Contains("record_discovery", names);
        Assert.Contains("record_expedition_moment", names);
        Assert.Contains("remember_traveler_detail", names);
        Assert.Contains("expedition_progress", names);

        var status = await client.CallToolAsync("visual_status");
        var statusText = Assert.IsType<TextContentBlock>(Assert.Single(status.Content));
        Assert.DoesNotContain(
            "An error occurred invoking",
            statusText.Text,
            StringComparison.OrdinalIgnoreCase);
    }
}
