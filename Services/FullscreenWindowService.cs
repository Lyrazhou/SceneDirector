using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace SceneDirector.Services;

public static class FullscreenWindowService
{
    private const uint MonitorDefaultToNearest = 2;
    private const uint MonitorInfoPrimary = 1;
    private const uint SwpNoOwnerZOrder = 0x0200;
    private const uint SwpFrameChanged = 0x0020;
    private const uint SwpShowWindow = 0x0040;
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoActivate = 0x0010;
    private const int GwlExStyle = -20;
    private const int WsExTransparent = 0x00000020;
    private static readonly IntPtr HwndTopmost = new(-1);

    public static bool CoverCurrentMonitor(Window window) => CoverMonitor(window, null);

    /// <summary>
    /// 设置展示窗口是否鼠标穿透。外部应用场景下开启，使点击直接落到外部窗口；
    /// 使用记号笔时关闭，让透明覆盖层可以接收绘制输入。
    /// </summary>
    public static void SetClickThrough(Window window, bool enabled)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) return;
        var style = GetWindowLong(handle, GwlExStyle);
        var updated = enabled ? style | WsExTransparent : style & ~WsExTransparent;
        if (updated != style) SetWindowLong(handle, GwlExStyle, updated);
    }

    /// <summary>
    /// 在不激活窗口的前提下把窗口提升到置顶序列最上层，用于外部窗口被激活后重新压住覆盖层。
    /// </summary>
    public static void BringToTop(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) return;
        SetWindowPos(handle, HwndTopmost, 0, 0, 0, 0,
            SwpNoMove | SwpNoSize | SwpNoActivate | SwpShowWindow);
    }

    public static IReadOnlyList<DisplayInfo> ListDisplays()
    {
        var displays = new List<DisplayInfo>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (monitor, _, _, _) =>
        {
            var info = new MonitorInfoEx { Size = Marshal.SizeOf<MonitorInfoEx>() };
            if (!GetMonitorInfo(monitor, ref info)) return true;
            var bounds = info.Monitor;
            displays.Add(new DisplayInfo(
                info.DeviceName.TrimEnd('\0'),
                $"显示器 {displays.Count + 1}",
                bounds.Left,
                bounds.Top,
                bounds.Right - bounds.Left,
                bounds.Bottom - bounds.Top,
                (info.Flags & MonitorInfoPrimary) != 0));
            return true;
        }, IntPtr.Zero);
        return displays;
    }

    public static bool CoverMonitor(Window window, string? deviceName)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) return false;

        var display = ListDisplays().FirstOrDefault(item =>
            !string.IsNullOrWhiteSpace(deviceName) &&
            string.Equals(item.DeviceName, deviceName, StringComparison.OrdinalIgnoreCase));

        if (display is null)
        {
            var monitor = MonitorFromWindow(handle, MonitorDefaultToNearest);
            var info = new MonitorInfoEx { Size = Marshal.SizeOf<MonitorInfoEx>() };
            if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info)) return false;
            var bounds = info.Monitor;
            display = new DisplayInfo(
                info.DeviceName.TrimEnd('\0'),
                "当前显示器",
                bounds.Left,
                bounds.Top,
                bounds.Right - bounds.Left,
                bounds.Bottom - bounds.Top,
                (info.Flags & MonitorInfoPrimary) != 0);
        }

        return SetWindowPos(handle, HwndTopmost, display.Left, display.Top,
            display.Width, display.Height,
            SwpNoOwnerZOrder | SwpFrameChanged | SwpShowWindow);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfoEx
    {
        public int Size;
        public Rect Monitor;
        public Rect Work;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
    }

    private delegate bool MonitorEnumProc(IntPtr monitor, IntPtr hdc, IntPtr rect, IntPtr data);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc callback, IntPtr data);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfoEx info);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hwnd, int index);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hwnd, int index, int newStyle);
}
