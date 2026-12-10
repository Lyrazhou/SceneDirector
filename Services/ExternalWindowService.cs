using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace SceneDirector.Services;

public sealed class ExternalWindowService
{
    private const int SwRestore = 9;
    private const int SwMaximize = 3;
    private const int GwOwner = 4;
    private const int GwlExStyle = -20;
    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpShowWindow = 0x0040;
    private const long WsExToolWindow = 0x00000080L;
    private const long WsExAppWindow = 0x00040000L;
    private const int DwmaCloaked = 14;

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    public IReadOnlyList<VisibleWindowInfo> ListVisibleWindows()
    {
        var windows = new List<VisibleWindowInfo>();
        EnumWindows((hWnd, _) =>
        {
            try
            {
                if (!IsWindowVisible(hWnd) || IsCloaked(hWnd)) return true;
                var title = GetWindowTitle(hWnd);
                if (string.IsNullOrWhiteSpace(title)) return true;
                var extendedStyle = GetWindowLongPtr(hWnd, GwlExStyle).ToInt64();
                if ((extendedStyle & WsExToolWindow) != 0) return true;
                var owner = GetWindow(hWnd, GwOwner);
                if (owner != IntPtr.Zero && (extendedStyle & WsExAppWindow) == 0) return true;
                GetWindowThreadProcessId(hWnd, out var processId);
                if (processId == unchecked((uint)Environment.ProcessId)) return true;
                windows.Add(new VisibleWindowInfo(title, GetProcessName(processId), processId, hWnd));
            }
            catch
            {
                // Window state and owning processes can change while enumerating.
            }
            return true;
        }, IntPtr.Zero);
        return windows;
    }

    public bool TryActivate(string titleOrKeyword) => TryActivate(titleOrKeyword, null, null);

    public bool TryActivate(string titleOrKeyword, string? processName) =>
        TryActivate(titleOrKeyword, processName, null);

    public bool Exists(string titleOrKeyword, string? processName = null) =>
        FindVisibleWindow(titleOrKeyword, processName) is not null;

    public bool Exists(string titleOrKeyword, string? processName, IReadOnlyList<VisibleWindowInfo>? windows) =>
        FindVisibleWindow(titleOrKeyword, processName, windows) is not null;

    public bool TryActivate(string titleOrKeyword, string? processName, string? displayDeviceName)
    {
        if (string.IsNullOrWhiteSpace(titleOrKeyword)) return false;

        var match = FindVisibleWindow(titleOrKeyword, processName);
        if (match is null) return false;

        try
        {
            if (!IsWindow(match.Handle) || !IsWindowVisible(match.Handle)) return false;
            ShowWindow(match.Handle, SwRestore);
            MoveToDisplay(match.Handle, displayDeviceName);
            ShowWindow(match.Handle, SwMaximize);
            return SetForegroundWindow(match.Handle);
        }
        catch
        {
            // The window may have closed between enumeration and activation.
            return false;
        }
    }

    private VisibleWindowInfo? FindVisibleWindow(string titleOrKeyword, string? processName,
        IReadOnlyList<VisibleWindowInfo>? windows = null)
    {
        if (string.IsNullOrWhiteSpace(titleOrKeyword)) return null;
        windows ??= ListVisibleWindows();
        if (!string.IsNullOrWhiteSpace(processName))
        {
            var normalizedProcessName = NormalizeProcessName(processName);
            var processMatches = windows.Where(window =>
                string.Equals(NormalizeProcessName(window.ProcessName), normalizedProcessName, StringComparison.OrdinalIgnoreCase)).ToList();
            var processMatch = processMatches.FirstOrDefault(window =>
                window.Title.Contains(titleOrKeyword, StringComparison.OrdinalIgnoreCase));
            if (processMatch is not null) return processMatch;
            if (processMatches.Count == 1) return processMatches[0];
        }
        return windows.FirstOrDefault(window =>
            window.Title.Contains(titleOrKeyword, StringComparison.OrdinalIgnoreCase));
    }

    private static void MoveToDisplay(IntPtr hWnd, string? deviceName)
    {
        if (string.IsNullOrWhiteSpace(deviceName)) return;
        var display = FullscreenWindowService.ListDisplays().FirstOrDefault(item =>
            string.Equals(item.DeviceName, deviceName, StringComparison.OrdinalIgnoreCase));
        if (display is null) return;
        SetWindowPos(hWnd, IntPtr.Zero, display.Left, display.Top, display.Width, display.Height,
            SwpNoZOrder | SwpShowWindow);
    }

    private static string NormalizeProcessName(string processName)
    {
        var trimmed = processName.Trim();
        return trimmed.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? trimmed[..^4] : trimmed;
    }

    private static string GetProcessName(uint processId)
    {
        if (processId == 0) return string.Empty;
        try
        {
            using var process = Process.GetProcessById(unchecked((int)processId));
            return process.ProcessName;
        }
        catch { return string.Empty; }
    }

    private static string GetWindowTitle(IntPtr hWnd)
    {
        var length = GetWindowTextLength(hWnd);
        if (length <= 0) return string.Empty;
        var builder = new StringBuilder(length + 1);
        GetWindowText(hWnd, builder, builder.Capacity);
        return builder.ToString();
    }

    private static bool IsCloaked(IntPtr hWnd)
    {
        try
        {
            return DwmGetWindowAttribute(hWnd, DwmaCloaked, out int cloaked, Marshal.SizeOf<int>()) == 0 && cloaked != 0;
        }
        catch { return false; }
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindow(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int GetWindowTextLength(IntPtr hWnd);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr GetWindow(IntPtr hWnd, int command);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int index);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(IntPtr hWnd, int command);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);

    [DllImport("dwmapi.dll", SetLastError = true)]
    private static extern int DwmGetWindowAttribute(IntPtr hWnd, int attribute, out int value, int valueSize);
}
