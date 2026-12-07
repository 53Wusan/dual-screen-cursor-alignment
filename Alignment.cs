using System;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal sealed class DisplayPair
{
    internal readonly Rectangle Left, Right;
    internal readonly string Signature;

    internal DisplayPair(Rectangle left, Rectangle right, string signature)
    {
        Left = left;
        Right = right;
        Signature = signature;
    }

    internal static DisplayPair Read()
    {
        var screens = Screen.AllScreens.OrderBy(screen => screen.Bounds.Left).ToArray();
        if (screens.Length != 2) return null;

        Rectangle left = screens[0].Bounds;
        Rectangle right = screens[1].Bounds;
        if (left.Right != right.Left || left.Top >= right.Bottom || right.Top >= left.Bottom)
            return null;

        string leftId = Native.MonitorId(screens[0].DeviceName);
        string rightId = Native.MonitorId(screens[1].DeviceName);
        if (leftId == null || rightId == null) return null;

        string signature = string.Join("|", leftId, left.Width.ToString(), left.Height.ToString(),
            rightId, right.Width.ToString(), right.Height.ToString());
        return new DisplayPair(left, right, signature);
    }
}

internal sealed class Alignment
{
    internal readonly DisplayPair Pair;
    internal readonly int LeftUpper, RightUpper, LeftLower, RightLower;
    private readonly double rightPerLeft;

    internal Alignment(DisplayPair pair, int leftUpper, int rightUpper, int leftLower, int rightLower)
    {
        if (leftUpper < 0 || rightUpper < 0 || leftLower >= pair.Left.Height ||
            rightLower >= pair.Right.Height || leftLower - leftUpper < 30 || rightLower - rightUpper < 30)
            throw new ArgumentException("请让下方参考线在两块屏上都明显低于上方参考线。");

        Pair = pair;
        LeftUpper = leftUpper;
        RightUpper = rightUpper;
        LeftLower = leftLower;
        RightLower = rightLower;
        rightPerLeft = (double)(rightLower - rightUpper) / (leftLower - leftUpper);
    }

    internal bool TryMap(Point current, Point proposed, out Point corrected)
    {
        corrected = proposed;
        bool toRight = current.X < Pair.Right.Left && proposed.X >= Pair.Right.Left;
        bool toLeft = current.X >= Pair.Right.Left && proposed.X < Pair.Right.Left;
        if (!toRight && !toLeft) return false;
        Rectangle from = toRight ? Pair.Left : Pair.Right;
        Rectangle to = toRight ? Pair.Right : Pair.Left;
        if (!from.Contains(current)) return false;

        double sourceY = proposed.Y - from.Top;
        double mappedY = toRight
            ? RightUpper + (sourceY - LeftUpper) * rightPerLeft
            : LeftUpper + (sourceY - RightUpper) / rightPerLeft;

        if (mappedY < 0 || mappedY >= to.Height)
        {
            // Keep the pointer on its screen when the physical edge has no screen across from it.
            corrected = new Point(toRight ? from.Right - 1 : from.Left,
                Math.Max(from.Top, Math.Min(from.Bottom - 1, proposed.Y)));
            return true;
        }

        corrected = new Point(Math.Max(to.Left, Math.Min(to.Right - 1, proposed.X)),
            to.Top + Math.Min(to.Height - 1, (int)Math.Round(mappedY)));
        return corrected != proposed;
    }
}

internal sealed class MouseHook : IDisposable
{
    private readonly Native.HookProc callback;
    private IntPtr handle;
    private bool moving;
    internal readonly Alignment Alignment;

    internal MouseHook(Alignment alignment)
    {
        Alignment = alignment;
        callback = Process;
        handle = Native.SetWindowsHookEx(14, callback, Native.GetModuleHandle(null), 0);
        if (handle == IntPtr.Zero)
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
    }

    private IntPtr Process(int code, IntPtr message, IntPtr data)
    {
        if (!moving && code == 0 && message == (IntPtr)0x0200)
        {
            var proposed = new Point(Marshal.ReadInt32(data), Marshal.ReadInt32(data, 4));
            Point current, corrected;
            Native.Rect clip;
            if (Native.GetCursorPos(out current) && Alignment.TryMap(current, proposed, out corrected) &&
                Native.GetClipCursor(out clip) && clip.Contains(corrected))
            {
                if (corrected == current) return (IntPtr)1;
                moving = true;
                bool moved = Native.SetCursorPos(corrected.X, corrected.Y);
                moving = false;
                if (moved) return (IntPtr)1;
            }
        }

        return Native.CallNextHookEx(handle, code, message, data);
    }

    public void Dispose()
    {
        if (handle == IntPtr.Zero) return;
        Native.UnhookWindowsHookEx(handle);
        handle = IntPtr.Zero;
    }
}

internal static class Native
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct Rect
    {
        internal int Left, Top, Right, Bottom;
        internal bool Contains(Point point)
        {
            return point.X >= Left && point.X < Right && point.Y >= Top && point.Y < Bottom;
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DisplayDevice
    {
        internal int Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] internal string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] internal string Description;
        internal int Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] internal string DeviceId;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] internal string DeviceKey;
    }

    internal static string MonitorId(string display)
    {
        var monitor = new DisplayDevice { Size = Marshal.SizeOf(typeof(DisplayDevice)) };
        for (int index = 0; EnumDisplayDevices(display, index, ref monitor, 1); index++)
        {
            if ((monitor.Flags & 1) != 0 && !string.IsNullOrEmpty(monitor.DeviceId))
                return monitor.DeviceId;
        }
        return null;
    }

    internal delegate IntPtr HookProc(int code, IntPtr message, IntPtr data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplayDevices(string device, int index, ref DisplayDevice output, int flags);
    [DllImport("user32.dll", SetLastError = true)]
    internal static extern IntPtr SetWindowsHookEx(int id, HookProc callback, IntPtr module, uint thread);
    [DllImport("user32.dll")]
    internal static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")]
    internal static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
    [DllImport("user32.dll")]
    internal static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll")]
    internal static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")]
    internal static extern bool GetClipCursor(out Rect rect);
    [DllImport("user32.dll", SetLastError = true)]
    internal static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
    [DllImport("user32.dll")]
    internal static extern bool UnregisterHotKey(IntPtr window, int id);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    internal static extern IntPtr GetModuleHandle(string module);
}
