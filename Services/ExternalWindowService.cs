using System.Runtime.InteropServices;
using System.Text;

namespace SceneDirector.Services;

public sealed class ExternalWindowService
{
    private const int SwRestore = 9;
    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    public bool TryActivate(string titleOrKeyword)
    {
        if (string.IsNullOrWhiteSpace(titleOrKeyword)) return false;

        IntPtr match = IntPtr.Zero;
        EnumWindows((hWnd, _) =>
        {
            if (!IsWindowVisible(hWnd)) return true;
            var title = GetWindowTitle(hWnd);
            if (title.Contains(titleOrKeyword, StringComparison.OrdinalIgnoreCase))
            {
                match = hWnd;
                return false;
            }
            return true;
        }, IntPtr.Zero);

        if (match == IntPtr.Zero) return false;
        ShowWindow(match, SwRestore);
        SetForegroundWindow(match);
        return true;
    }

    private static string GetWindowTitle(IntPtr hWnd)
    {
        var length = GetWindowTextLength(hWnd);
        if (length == 0) return string.Empty;
        var builder = new StringBuilder(length + 1);
        GetWindowText(hWnd, builder, builder.Capacity);
        return builder.ToString();
    }

    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowTextLength(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int command);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
}
