using System.Drawing;
using System.Runtime.InteropServices;
using Sodalis.Models;
using Windows.Foundation;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using WinRT;

namespace Sodalis.Capture;

public sealed class WindowsGraphicsCapture : IGameCapture
{
    private const uint D3DDriverTypeHardware = 1;
    private const uint D3DDriverTypeWarp = 5;
    private const uint D3D11CreateDeviceBgraSupport = 0x20;
    private const uint D3D11SdkVersion = 7;

    private static readonly Guid GraphicsCaptureItemGuid =
        new("79C3F95B-31F7-4EC2-A464-632EF5D30760");
    private static readonly Guid DxgiDeviceGuid =
        new("54EC77FA-1377-44E6-8C32-88FD5F44C84C");

    private readonly IDirect3DDevice _winRtDevice;

    public WindowsGraphicsCapture()
    {
        if (!GraphicsCaptureSession.IsSupported())
        {
            throw new PlatformNotSupportedException("Windows.Graphics.Capture is unavailable.");
        }

        var hresult = D3D11CreateDevice(
            0,
            D3DDriverTypeHardware,
            0,
            D3D11CreateDeviceBgraSupport,
            0,
            0,
            D3D11SdkVersion,
            out var nativeDevice,
            out _,
            out var nativeContext);
        if (hresult < 0)
        {
            hresult = D3D11CreateDevice(
                0,
                D3DDriverTypeWarp,
                0,
                D3D11CreateDeviceBgraSupport,
                0,
                0,
                D3D11SdkVersion,
                out nativeDevice,
                out _,
                out nativeContext);
        }

        Marshal.ThrowExceptionForHR(hresult);
        try
        {
            var queryGuid = DxgiDeviceGuid;
            Marshal.ThrowExceptionForHR(
                Marshal.QueryInterface(nativeDevice, in queryGuid, out var dxgiDevice));
            try
            {
                Marshal.ThrowExceptionForHR(
                    CreateDirect3D11DeviceFromDXGIDevice(dxgiDevice, out var inspectable));
                try
                {
                    _winRtDevice = MarshalInterface<IDirect3DDevice>.FromAbi(inspectable);
                }
                finally
                {
                    Marshal.Release(inspectable);
                }
            }
            finally
            {
                Marshal.Release(dxgiDevice);
            }
        }
        finally
        {
            if (nativeContext != 0)
            {
                Marshal.Release(nativeContext);
            }

            if (nativeDevice != 0)
            {
                Marshal.Release(nativeDevice);
            }
        }
    }

    public string Name => "Windows.Graphics.Capture";

    public async Task<CapturedFrame> CaptureAsync(
        GameWindow window,
        CancellationToken cancellationToken = default)
    {
        if (window.IsMinimized)
        {
            throw new GameCaptureException("Outer Wilds is minimized; capture frames may be stale.");
        }

        GraphicsCaptureItem? item = null;
        Direct3D11CaptureFramePool? framePool = null;
        GraphicsCaptureSession? session = null;
        try
        {
            item = CreateItemForWindow(window.Handle);
            framePool = Direct3D11CaptureFramePool.CreateFreeThreaded(
                _winRtDevice,
                DirectXPixelFormat.B8G8R8A8UIntNormalized,
                2,
                item.Size);
            session = framePool.CreateCaptureSession(item);
            session.IsCursorCaptureEnabled = false;

            var completion = new TaskCompletionSource<SoftwareBitmap>(
                TaskCreationOptions.RunContinuationsAsynchronously);
            TypedEventHandler<Direct3D11CaptureFramePool, object>? handler = null;
            handler = (sender, _) =>
            {
                try
                {
                    using var frame = sender.TryGetNextFrame();
                    if (frame is null)
                    {
                        return;
                    }

                    _ = CompleteFrameAsync(frame.Surface, completion);
                }
                catch (Exception exception)
                {
                    completion.TrySetException(exception);
                }
            };

            framePool.FrameArrived += handler;
            try
            {
                session.StartCapture();
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(3));
                using var registration = timeout.Token.Register(
                    () => completion.TrySetCanceled(timeout.Token));
                using var softwareBitmap = await completion.Task.ConfigureAwait(false);
                var bitmap = await ConvertToBitmapAsync(softwareBitmap).ConfigureAwait(false);
                return new CapturedFrame(
                    bitmap,
                    DateTimeOffset.UtcNow,
                    window.Handle,
                    window.Title,
                    Name);
            }
            finally
            {
                framePool.FrameArrived -= handler;
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new GameCaptureException("Windows.Graphics.Capture timed out waiting for a frame.");
        }
        catch (Exception exception) when (exception is not GameCaptureException)
        {
            throw new GameCaptureException("Windows.Graphics.Capture failed.", exception);
        }
        finally
        {
            session?.Dispose();
            framePool?.Dispose();
        }
    }

    public void Dispose()
    {
        _winRtDevice.Dispose();
    }

    private static async Task CompleteFrameAsync(
        IDirect3DSurface surface,
        TaskCompletionSource<SoftwareBitmap> completion)
    {
        try
        {
            var bitmap = await SoftwareBitmap.CreateCopyFromSurfaceAsync(
                surface,
                BitmapAlphaMode.Ignore);
            if (!completion.TrySetResult(bitmap))
            {
                bitmap.Dispose();
            }
        }
        catch (Exception exception)
        {
            completion.TrySetException(exception);
        }
    }

    private static GraphicsCaptureItem CreateItemForWindow(nint handle)
    {
        var interop = GraphicsCaptureItem.As<IGraphicsCaptureItemInterop>();
        var pointer = interop.CreateForWindow(handle, GraphicsCaptureItemGuid);
        try
        {
            return GraphicsCaptureItem.FromAbi(pointer);
        }
        finally
        {
            Marshal.Release(pointer);
        }
    }

    private static async Task<Bitmap> ConvertToBitmapAsync(SoftwareBitmap bitmap)
    {
        using var stream = new InMemoryRandomAccessStream();
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.JpegEncoderId, stream);
        encoder.SetSoftwareBitmap(bitmap);
        encoder.IsThumbnailGenerated = false;
        await encoder.FlushAsync();
        stream.Seek(0);

        using var reader = new DataReader(stream.GetInputStreamAt(0));
        var length = checked((uint)stream.Size);
        _ = await reader.LoadAsync(length);
        var bytes = new byte[checked((int)length)];
        reader.ReadBytes(bytes);
        using var memory = new MemoryStream(bytes, writable: false);
        using var decoded = new Bitmap(memory);
        return new Bitmap(decoded);
    }

    [ComImport]
    [Guid("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [ComVisible(true)]
    private interface IGraphicsCaptureItemInterop
    {
        nint CreateForWindow([In] nint window, in Guid interfaceId);

        nint CreateForMonitor([In] nint monitor, in Guid interfaceId);
    }

    [DllImport("d3d11.dll", EntryPoint = "CreateDirect3D11DeviceFromDXGIDevice")]
    private static extern int CreateDirect3D11DeviceFromDXGIDevice(
        nint dxgiDevice,
        out nint graphicsDevice);

    [DllImport("d3d11.dll", EntryPoint = "D3D11CreateDevice")]
    private static extern int D3D11CreateDevice(
        nint adapter,
        uint driverType,
        nint software,
        uint flags,
        nint featureLevels,
        uint featureLevelCount,
        uint sdkVersion,
        out nint device,
        out uint featureLevel,
        out nint immediateContext);
}
