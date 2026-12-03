using System.Runtime.InteropServices;
using System.Windows;

namespace SceneDirector.Services;

/// <summary>
/// 读取全局鼠标位置和按键状态，使聚光灯在鼠标位于主屏导播台时也能正确响应。
/// </summary>
public static class NativeCursor
{
    private const int VkLeftButton = 0x01;

    [StructLayout(LayoutKind.Sequential)]
    private struct Point32
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out Point32 point);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int virtualKey);

    public static bool TryGetPosition(out System.Windows.Point position)
    {
        if (GetCursorPos(out var point))
        {
            position = new System.Windows.Point(point.X, point.Y);
            return true;
        }

        position = default;
        return false;
    }

    public static bool IsLeftButtonDown => (GetAsyncKeyState(VkLeftButton) & 0x8000) != 0;
}
