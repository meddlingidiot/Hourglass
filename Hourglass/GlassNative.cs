using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Hourglass;

/// <summary>
/// The Win32 the hourglass needs: styles that make it furniture, a region that makes its empty
/// corners not exist, the cursor, and a noise.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class GlassNative
{
    private const int GwlExStyle = -20;

    private const int WsExNoActivate = 0x08000000;
    private const int WsExToolWindow = 0x00000080;

    private static readonly IntPtr HwndTopmost = new(-1);
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoActivate = 0x0010;

    private const uint SndAsync = 0x0001;
    private const uint SndNoDefault = 0x0002;
    private const uint SndAlias = 0x00010000;

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X, Y;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr GetWindowLongPtrW(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtrW(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(
        IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    private static extern int SetWindowRgn(IntPtr hWnd, IntPtr hRgn, bool redraw);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateRectRgn(int left, int top, int right, int bottom);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out NativePoint point);

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    private static extern bool PlaySoundW(string? sound, IntPtr module, uint flags);

    /// <summary>
    /// Out of Alt+Tab, and never the active window. Unlike the lamp this one is meant to be
    /// clicked — but a click on an hourglass should not take the caret out of the editor the
    /// pomodoro is supposed to be keeping somebody in.
    /// </summary>
    public static void Apply(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return;

        // Widened through uint first: style bits are a bit pattern, not a number.
        var mask = (long)(uint)(WsExNoActivate | WsExToolWindow);
        var current = (long)GetWindowLongPtrW(hwnd, GwlExStyle);
        if ((current | mask) != current) SetWindowLongPtrW(hwnd, GwlExStyle, (IntPtr)(current | mask));
    }

    /// <summary>
    /// Back to the top of the z-order. "Topmost" is a band the shell is also in, so this is
    /// worth doing on a timer rather than once.
    /// </summary>
    public static void KeepOnTop(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return;
        SetWindowPos(hwnd, HwndTopmost, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate);
    }

    /// <summary>
    /// Cut the window down to a rectangle, in physical pixels from its own top-left.
    /// </summary>
    /// <remarks>
    /// The window has to be big enough for the glass to turn right over in, which makes it
    /// mostly empty corners — and a transparent pixel still belongs to the window and still
    /// swallows the click. A region is what makes the corners really not there.
    /// </remarks>
    public static void SetRegion(IntPtr hwnd, int left, int top, int right, int bottom)
    {
        if (hwnd == IntPtr.Zero) return;

        // The window owns the region once it is set; it is not ours to delete.
        SetWindowRgn(hwnd, CreateRectRgn(left, top, right, bottom), true);
    }

    /// <summary>
    /// Where the mouse is on the screen, in physical pixels. Asked of Windows rather than worked
    /// out from a pointer event, because the event's position is relative to a window that is
    /// itself being dragged.
    /// </summary>
    public static (int X, int Y)? Cursor() =>
        GetCursorPos(out var point) ? (point.X, point.Y) : null;

    /// <summary>The sand has run out. Whatever the machine's own "notice this" sound is.</summary>
    public static void Chime()
    {
        try
        {
            PlaySoundW("SystemExclamation", IntPtr.Zero, SndAlias | SndAsync | SndNoDefault);
        }
        catch
        {
            // No sound device, no winmm: it is still an hourglass.
        }
    }
}
