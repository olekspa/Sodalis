using System.Diagnostics;
using System.Net.Http.Headers;
using System.Reflection;
using System.Text.Json;
using Sodalis.Diagnostics;

namespace Sodalis.Configuration;

public static class ReleaseUpdateChecker
{
    private static readonly Uri ReleasesUri =
        new("https://api.github.com/repos/olekspa/Sodalis/releases?per_page=1");

    public static async Task CheckAndNotifyAsync(
        AppSettings settings,
        AppLog log,
        CancellationToken cancellationToken = default)
    {
        if (!settings.UpdateCheckEnabled)
        {
            return;
        }

        try
        {
            using var client = new HttpClient();
            client.DefaultRequestHeaders.UserAgent.Add(
                new ProductInfoHeaderValue("Sodalis", CurrentVersion()));
            using var response = await client.GetAsync(ReleasesUri, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return;
            }

            using var document = JsonDocument.Parse(
                await response.Content.ReadAsStringAsync(cancellationToken));
            var release = document.RootElement.EnumerateArray().FirstOrDefault();
            if (release.ValueKind != JsonValueKind.Object
                || release.GetProperty("draft").GetBoolean())
            {
                return;
            }

            var tag = release.GetProperty("tag_name").GetString();
            if (string.IsNullOrWhiteSpace(tag)
                || tag.TrimStart('v').Equals(
                    CurrentVersion(),
                    StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            var installer = release.GetProperty("assets")
                .EnumerateArray()
                .FirstOrDefault(
                    asset => asset.GetProperty("name").GetString()
                        ?.StartsWith("Sodalis-Setup-", StringComparison.OrdinalIgnoreCase)
                        == true);
            if (installer.ValueKind != JsonValueKind.Object)
            {
                return;
            }

            var url = installer.GetProperty("browser_download_url").GetString();
            if (string.IsNullOrWhiteSpace(url))
            {
                return;
            }

            if (MessageBox.Show(
                    $"Sodalis {tag} is available. Open the approved installer download page?\n\n"
                        + "The update will not install automatically.",
                    "Sodalis update available",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Information,
                    MessageBoxDefaultButton.Button2) == DialogResult.Yes)
            {
                Process.Start(
                    new ProcessStartInfo(url) { UseShellExecute = true });
            }
        }
        catch (Exception exception)
        {
            log.WarningRateLimited(
                "release-update-check",
                $"Update check failed: {exception.Message}",
                TimeSpan.FromHours(6));
        }
    }

    private static string CurrentVersion() =>
        (Assembly.GetExecutingAssembly()
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()
            ?.InformationalVersion
            ?.Split('+', 2)[0])
        ?? Assembly.GetExecutingAssembly().GetName().Version?.ToString(3)
        ?? "0.1.0";
}
