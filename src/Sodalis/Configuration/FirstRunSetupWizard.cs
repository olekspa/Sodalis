using System.Text.Json;
using System.Text.Json.Nodes;

namespace Sodalis.Configuration;

public static class FirstRunSetupWizard
{
    public static bool EnsureConfigured(AppPaths paths, bool force = false)
    {
        if (!force && HasValidConfiguration(paths.UserSettingsFile))
        {
            return true;
        }

        var detected = InstallationDiscovery.Detect();
        if (!force
            && IsValidExecutable(detected.GameExecutablePath, "OuterWilds.exe")
            && IsValidExecutable(detected.OwmlLauncherPath, "OWML.Launcher.exe"))
        {
            SaveSettings(
                paths,
                detected.GameExecutablePath!,
                detected.OwmlLauncherPath!);
            return true;
        }

        using var form = new Form
        {
            Text = "Sodalis first-run setup",
            Width = 700,
            Height = 300,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            StartPosition = FormStartPosition.CenterScreen,
        };
        var game = AddPathRow(
            form,
            "Outer Wilds executable",
            detected.GameExecutablePath,
            24,
            "OuterWilds.exe");
        var owml = AddPathRow(
            form,
            "OWML launcher",
            detected.OwmlLauncherPath,
            92,
            "OWML.Launcher.exe");
        var explanation = new Label
        {
            Left = 18,
            Top = 158,
            Width = 640,
            Height = 38,
            Text = "Sodalis uses your signed-in Codex account and needs no API key. "
                + "Owned Voice uses the Windows default microphone and playback device.",
        };
        form.Controls.Add(explanation);
        var save = new Button
        {
            Text = "Save and validate",
            Left = 470,
            Top = 210,
            Width = 170,
            DialogResult = DialogResult.OK,
        };
        form.Controls.Add(save);
        form.AcceptButton = save;

        if (form.ShowDialog() != DialogResult.OK)
        {
            return false;
        }

        if (!IsValidExecutable(game.Text, "OuterWilds.exe")
            || !IsValidExecutable(owml.Text, "OWML.Launcher.exe"))
        {
            MessageBox.Show(
                "Select a valid OuterWilds.exe and OWML.Launcher.exe.",
                "Setup incomplete",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return EnsureConfigured(paths, force: true);
        }

        SaveSettings(paths, game.Text, owml.Text);
        return true;
    }

    public static IReadOnlyList<string> Validate(AppPaths paths)
    {
        var settings = AppSettings.Load(paths.SettingsFile);
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(settings.GameExecutablePath)
            || !File.Exists(settings.GameExecutablePath))
        {
            errors.Add("Outer Wilds executable is missing.");
        }
        if (string.IsNullOrWhiteSpace(settings.OwmlLauncherPath)
            || !File.Exists(settings.OwmlLauncherPath))
        {
            errors.Add("OWML launcher is missing.");
        }
        try
        {
            _ = Codex.CodexAppServerClient.LocateExecutable(
                settings.CodexExecutablePath);
        }
        catch (Exception exception)
        {
            errors.Add(exception.Message);
        }
        return errors;
    }

    private static TextBox AddPathRow(
        Form form,
        string label,
        string? initialValue,
        int top,
        string expectedFile)
    {
        form.Controls.Add(
            new Label { Left = 18, Top = top, Width = 170, Text = label });
        var text = new TextBox
        {
            Left = 190,
            Top = top - 4,
            Width = 390,
            Text = initialValue ?? "",
        };
        form.Controls.Add(text);
        var browse = new Button
        {
            Left = 590,
            Top = top - 5,
            Width = 70,
            Text = "Browse",
        };
        browse.Click += (_, _) =>
        {
            try
            {
                using var dialog = new OpenFileDialog
                {
                    Title = $"Select {expectedFile}",
                    Filter = $"{expectedFile}|{expectedFile}"
                        + "|Executable files (*.exe)|*.exe"
                        + "|All files (*.*)|*.*",
                    FileName = expectedFile,
                    DefaultExt = "exe",
                    AddExtension = true,
                    CheckFileExists = true,
                    CheckPathExists = true,
                    DereferenceLinks = true,
                    RestoreDirectory = true,
                    ValidateNames = true,
                };
                var initialDirectory = Path.GetDirectoryName(text.Text);
                if (initialDirectory is not null
                    && Directory.Exists(initialDirectory))
                {
                    dialog.InitialDirectory = initialDirectory;
                }

                if (dialog.ShowDialog(form) == DialogResult.OK)
                {
                    text.Text = dialog.FileName;
                }
            }
            catch (Exception exception)
            {
                MessageBox.Show(
                    form,
                    $"Windows could not open the file picker: {exception.Message}",
                    "Browse failed",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        };
        form.Controls.Add(browse);
        return text;
    }

    private static bool IsValidExecutable(string? path, string expectedFile) =>
        !string.IsNullOrWhiteSpace(path)
        && File.Exists(path)
        && string.Equals(
            Path.GetFileName(path),
            expectedFile,
            StringComparison.OrdinalIgnoreCase);

    private static bool HasValidConfiguration(string settingsFile)
    {
        if (!File.Exists(settingsFile))
        {
            return false;
        }

        try
        {
            var settings = AppSettings.Load(settingsFile);
            return IsValidExecutable(
                    settings.GameExecutablePath,
                    "OuterWilds.exe")
                && IsValidExecutable(
                    settings.OwmlLauncherPath,
                    "OWML.Launcher.exe");
        }
        catch (Exception exception)
            when (exception is IOException
                or JsonException
                or InvalidDataException)
        {
            return false;
        }
    }

    private static void SaveSettings(
        AppPaths paths,
        string gameExecutable,
        string owmlLauncher)
    {
        var template = LoadSettingsTemplate(paths);
        template["gameExecutablePath"] = Path.GetFullPath(gameExecutable);
        template["owmlLauncherPath"] = Path.GetFullPath(owmlLauncher);
        template["ownedVoicePhysicalMicrophoneContains"] = "Windows default";
        template["ownedVoicePlaybackContains"] = "Windows default";
        Directory.CreateDirectory(paths.DataDirectory);
        var temporary = paths.UserSettingsFile + ".tmp";
        File.WriteAllText(
            temporary,
            template.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temporary, paths.UserSettingsFile, overwrite: true);
    }

    private static JsonObject LoadSettingsTemplate(AppPaths paths)
    {
        foreach (var candidate in new[]
        {
            paths.UserSettingsFile,
            paths.DefaultSettingsFile,
        })
        {
            if (!File.Exists(candidate))
            {
                continue;
            }

            try
            {
                return JsonNode.Parse(File.ReadAllText(candidate))?.AsObject()
                    ?? new JsonObject();
            }
            catch (Exception exception)
                when (exception is IOException
                    or JsonException
                    or InvalidOperationException)
            {
            }
        }

        return new JsonObject();
    }
}
