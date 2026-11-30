using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace SceneDirector.Services;

public sealed class GlobalHotkeyService : IDisposable
{
    private const int WmHotkey = 0x0312;
    private const uint ModControl = 0x0002;
    private const uint ModShift = 0x0004;
    private const uint VkF1 = 0x70;
    private readonly HwndSource _source;
    private readonly Dictionary<int, Action> _handlers = [];
    private int _nextId = 1000;

    public GlobalHotkeyService(Window window)
    {
        var handle = new WindowInteropHelper(window).EnsureHandle();
        _source = HwndSource.FromHwnd(handle) ?? throw new InvalidOperationException("无法创建快捷键窗口句柄。");
        _source.AddHook(WndProc);
    }

    public bool RegisterFunctionKey(int functionKey, Action handler)
    {
        if (functionKey is < 1 or > 12) throw new ArgumentOutOfRangeException(nameof(functionKey));
        var id = _nextId++;
        var virtualKey = VkF1 + (uint)(functionKey - 1);
        if (!RegisterHotKey(_source.Handle, id, ModControl | ModShift, virtualKey)) return false;
        _handlers[id] = handler;
        return true;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmHotkey && _handlers.TryGetValue(wParam.ToInt32(), out var handler))
        {
            handler();
            handled = true;
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        foreach (var id in _handlers.Keys) UnregisterHotKey(_source.Handle, id);
        _handlers.Clear();
        _source.RemoveHook(WndProc);
        _source.Dispose();
    }

    [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}
