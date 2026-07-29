using System.Diagnostics;
using System.Drawing;
using Sodalis.Capture;

namespace Sodalis.Tests;

public sealed class WindowsGraphicsCaptureTests
{
    [Fact(Timeout = 20_000)]
    [Trait("Category", "WindowsIntegration")]
    public async Task CapturesARealWindowWithoutDesktopCropping()
    {
        var completion = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(
            () =>
            {
                try
                {
                    ApplicationConfiguration.Initialize();
                    using var form = new Form
                    {
                        Text = "Sodalis capture self-test",
                        BackColor = Color.DarkSlateBlue,
                        ClientSize = new Size(640, 360),
                        StartPosition = FormStartPosition.Manual,
                        Location = new Point(40, 40),
                        ShowInTaskbar = false,
                        TopMost = true,
                    };
                    form.Show();
                    Application.DoEvents();
                    Thread.Sleep(150);
                    Application.DoEvents();

                    using var capture = new WindowsGraphicsCapture();
                    using var frame = capture.CaptureAsync(
                            new GameWindow(
                                form.Handle,
                                (uint)Environment.ProcessId,
                                Process.GetCurrentProcess().ProcessName,
                                form.Text,
                                IsMinimized: false,
                                IsVisible: true))
                        .GetAwaiter()
                        .GetResult();
                    Assert.True(frame.Bitmap.Width >= 600);
                    Assert.True(frame.Bitmap.Height >= 300);
                    Assert.Equal("Windows.Graphics.Capture", frame.Backend);
                    form.Close();
                    completion.SetResult();
                }
                catch (Exception exception)
                {
                    completion.SetException(exception);
                }
            });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        await completion.Task;
        thread.Join(TimeSpan.FromSeconds(2));
    }
}
