using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Server;
using Sodalis.Configuration;
using Sodalis.Ipc;
using Sodalis.Lore;

namespace Sodalis.Mcp;

public static class SodalisMcpHost
{
    public static async Task RunAsync(AppPaths paths, CancellationToken cancellationToken)
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Logging.ClearProviders();
        builder.Logging.AddConsole(
            options =>
            {
                options.LogToStandardErrorThreshold = LogLevel.Trace;
            });
        builder.Logging.SetMinimumLevel(LogLevel.Warning);

        builder.Services.AddSingleton(paths);
        builder.Services.AddSingleton<CompanionPipeClient>();
        builder.Services.AddSingleton<CompanionTrayLauncher>();
        builder.Services.AddSingleton<LoreIndex>();
        builder.Services.AddSingleton<ExpeditionProgressStore>();
        builder.Services.AddSingleton<ExpeditionJournalStore>();
        builder.Services
            .AddMcpServer(
                options =>
                {
                    options.ServerInfo = new()
                    {
                        Name = "sodalis",
                        Version = "0.2.0",
                        Description = "Outer Wilds visual and expedition-context companion tools for Mica.",
                    };
                })
            .WithStdioServerTransport()
            .WithToolsFromAssembly();

        await builder.Build().RunAsync(cancellationToken);
    }
}
