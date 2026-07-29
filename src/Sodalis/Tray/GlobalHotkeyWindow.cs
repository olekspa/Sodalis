using System.Runtime.InteropServices;

namespace Sodalis.Tray;

internal sealed class GlobalHotkeyWindow : NativeWindow, IDisposable
{
    private const int HotkeyMessage = 0x0312;
    private const int HotkeyId = 0x534F;
    private const uint ModifierControl = 0x0002;
    private const uint ModifierShift = 0x0004;
    private const uint ModifierNoRepeat = 0x4000;
    private const uint VirtualKeyF9 = 0x78;

    public GlobalHotkeyWindow()
    {
        CreateHandle(
            new CreateParams
            {
                Caption = "SodalisHotkeyWindow",
                Parent = new nint(-3),
            });
        if (!RegisterHotKey(
                Handle,
                HotkeyId,
                ModifierControl | ModifierShift | ModifierNoRepeat,
                VirtualKeyF9))
        {
            throw new InvalidOperationException(
                $"Unable to register Ctrl+Shift+F9 (Win32 error {Marshal.GetLastWin32Error()}).");
        }
    }

    public event EventHandler? Pressed;

    public void Dispose()
    {
        _ = UnregisterHotKey(Handle, HotkeyId);
        DestroyHandle();
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == HotkeyMessage && message.WParam == HotkeyId)
        {
            Pressed?.Invoke(this, EventArgs.Empty);
        }

        base.WndProc(ref message);
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(
        nint window,
        int id,
        uint modifiers,
        uint virtualKey);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(nint window, int id);
}
