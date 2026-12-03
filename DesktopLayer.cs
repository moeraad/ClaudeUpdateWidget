using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace ClaudeUpdateWidget;

/// <summary>
/// Pins a window to the desktop: it stays beneath every app window, above the desktop icons,
/// and survives Win+D. The window is owned by Progman (the desktop) and forced to the bottom of
/// the z-order. Parenting into WorkerW is avoided because windows there sit behind the icon
/// layer and receive no mouse input, which would make the widget's buttons dead.
/// </summary>
public static class DesktopLayer
{
    private const int GWLP_HWNDPARENT = -8, GWL_EXSTYLE = -20;
    private const long WS_EX_TOOLWINDOW = 0x80;
    private const int WM_WINDOWPOSCHANGING = 0x46;
    private const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10;
    private static readonly IntPtr HWND_BOTTOM = 1;

    public static void Attach(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;

        // Hide from Alt+Tab.
        SetWindowLongPtr(handle, GWL_EXSTYLE, (IntPtr)(GetWindowLongPtr(handle, GWL_EXSTYLE) | WS_EX_TOOLWINDOW));

        var desktop = FindWindow("Progman", null);
        if (desktop != IntPtr.Zero) SetWindowLongPtr(handle, GWLP_HWNDPARENT, desktop);

        HwndSource.FromHwnd(handle)!.AddHook(KeepAtBottom);
        SetWindowPos(handle, HWND_BOTTOM, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE);
    }

    private static IntPtr KeepAtBottom(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_WINDOWPOSCHANGING)
        {
            var position = Marshal.PtrToStructure<WINDOWPOS>(lParam);
            if ((position.flags & SWP_NOZORDER) == 0)
            {
                position.hwndInsertAfter = HWND_BOTTOM;
                Marshal.StructureToPtr(position, lParam, false);
            }
        }
        return IntPtr.Zero;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WINDOWPOS
    {
        public IntPtr hwnd, hwndInsertAfter;
        public int x, y, cx, cy;
        public uint flags;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string className, string? windowName);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(
        IntPtr hwnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);
}
