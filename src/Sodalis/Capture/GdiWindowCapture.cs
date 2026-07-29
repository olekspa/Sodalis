using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Sodalis.Models;

namespace Sodalis.Capture;

public sealed class GdiWindowCapture : IGameCapture
{
    private const int DwmExtendedFrameBounds = 9;
    private const int SourceCopy = 0x00CC0020;
    private const int CaptureBlt = 0x40000000;

    public string Name => "Desktop BitBlt";

    public Task<CapturedFrame> CaptureAsync(
        GameWindow window,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (window.IsMinimized)
        {
            throw new GameCaptureException("Outer Wilds is minimized; desktop capture is waiting.");
        }

        var rectangle = GetCaptureRectangle(window.Handle);
        if (rectangle.Width <= 1 || rectangle.Height <= 1)
        {
            throw new GameCaptureException("Outer Wilds has an invalid or empty capture rectangle.");
        }

        var bitmap = new Bitmap(rectangle.Width, rectangle.Height, PixelFormat.Format24bppRgb);
        using var graphics = Graphics.FromImage(bitmap);
        var destination = graphics.GetHdc();
        var source = GetDC(0);
        try
        {
            if (!BitBlt(
                    destination,
                    0,
                    0,
                    rectangle.Width,
                    rectangle.Height,
                    source,
                    rectangle.Left,
                    rectangle.Top,
                    SourceCopy | CaptureBlt))
            {
                throw new GameCaptureException(
                    $"Desktop capture failed with Win32 error {Marshal.GetLastWin32Error()}.");
            }
        }
        finally
        {
            _ = ReleaseDC(0, source);
            graphics.ReleaseHdc(destination);
        }

        return Task.FromResult(
            new CapturedFrame(
                bitmap,
                DateTimeOffset.UtcNow,
                window.Handle,
                window.Title,
                Name));
    }

    public void Dispose()
    {
    }

    private static Rectangle GetCaptureRectangle(nint handle)
    {
        if (DwmGetWindowAttribute(
                handle,
                DwmExtendedFrameBounds,
                out var bounds,
                Marshal.SizeOf<NativeRectangle>()) == 0)
        {
            return Rectangle.FromLTRB(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom);
        }

        if (!GetWindowRect(handle, out bounds))
        {
            throw new GameCaptureException(
                $"Unable to read the Outer Wilds window bounds (Win32 error {Marshal.GetLastWin32Error()}).");
        }

        return Rectangle.FromLTRB(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRectangle
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(
        nint window,
        int attribute,
        out NativeRectangle value,
        int valueSize);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(nint window, out NativeRectangle rectangle);

    [DllImport("user32.dll")]
    private static extern nint GetDC(nint window);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(nint window, nint deviceContext);

    [DllImport("gdi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool BitBlt(
        nint destination,
        int destinationX,
        int destinationY,
        int width,
        int height,
        nint source,
        int sourceX,
        int sourceY,
        int operation);
}
