using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace SceneDirector.Services;

public sealed class ExternalWindowService
{
    private const int SwRestore = 9;
    private const int GwOwner = 4;
    private const int GwlExStyle = -20;
    private const long WsExToolWindow = 0x00000080L;
    private const long WsExAppWindow = 0x00040000L;
    private const int DwmaCloaked = 14;

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    /// <summary>
    /// Lists visible, titled top-level windows that are likely to appear on the taskbar.
    /// Results are collected on the calling thread; callers may invoke this method from
    /// a worker thread and marshal the results to a UI dispatcher as needed.
    /// </summary>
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

                // Taskbar-like filtering: an unowned top-level window is eligible;
                // an owned window must explicitly opt into app-window behavior.
                var owner = GetWindow(hWnd, GwOwner);
                if (owner != IntPtr.Zero && (extendedStyle & WsExAppWindow) == 0) return true;

                GetWindowThreadProcessId(hWnd, out var processId);
                if (processId == unchecked((uint)Environment.ProcessId)) return true;
                var processName = GetProcessName(processId);
                windows.Add(new VisibleWindowInfo(title, processName, processId, hWnd));
            }
            catch
            {
                // Window state and owning processes can change while enumerating.
                // A single stale/unsupported window must not fail the whole scan.
            }

            return true;
        }, IntPtr.Zero);

        return windows;
    }

    /// <summary>
    /// Activates the first visible window whose title contains the supplied text.
    /// </summary>
    public bool TryActivate(string titleOrKeyword) => TryActivate(titleOrKeyword, null);

    /// <summary>
    /// Prefers a title match belonging to processName (with or without .exe).
    /// If no such process/title match is available, falls back to title-only matching.
    /// </summary>
    public bool TryActivate(string titleOrKeyword, string? processName)
    {
        if (string.IsNullOrWhiteSpace(titleOrKeyword)) return false;

        var windows = ListVisibleWindows();
        VisibleWindowInfo? match = null;
        if (!string.IsNullOrWhiteSpace(processName))
        {
            var normalizedProcessName = NormalizeProcessName(processName);
            var processMatches = windows.Where(window =>
                string.Equals(NormalizeProcessName(window.ProcessName), normalizedProcessName, StringComparison.OrdinalIgnoreCase)).ToList();
            match = processMatches.FirstOrDefault(window => window.Title.Contains(titleOrKeyword, StringComparison.OrdinalIgnoreCase));
            if (match is null && processMatches.Count == 1) match = processMatches[0];
        }

        match ??= windows.FirstOrDefault(window =>
            window.Title.Contains(titleOrKeyword, StringComparison.OrdinalIgnoreCase));

        if (match is null) return false;

        try
        {
            if (!IsWindow(match.Handle) || !IsWindowVisible(match.Handle)) return false;
            ShowWindow(match.Handle, SwRestore);
            return SetForegroundWindow(match.Handle);
        }
        catch
        {
            // The window may have closed between enumeration and activation.
            return false;
        }
    }

    private static string NormalizeProcessName(string processName)
    {
        var trimmed = processName.Trim();
        return trimmed.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? trimmed[..^4]
            : trimmed;
    }

    private static string GetProcessName(uint processId)
    {
        if (processId == 0) return string.Empty;

        try
        {
            using var process = Process.GetProcessById(unchecked((int)processId));
            return process.ProcessName;
        }
        catch
        {
            // Process may have exited or access may be denied.
            return string.Empty;
        }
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
            return DwmGetWindowAttribute(hWnd, DwmaCloaked, out int cloaked, Marshal.SizeOf<int>()) == 0
                && cloaked != 0;
        }
        catch
        {
            // DWM may be unavailable; the other visibility checks still apply.
            return false;
        }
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

    [DllImport("dwmapi.dll", SetLastError = true)]
    private static extern int DwmGetWindowAttribute(IntPtr hWnd, int attribute, out int value, int valueSize);
}
