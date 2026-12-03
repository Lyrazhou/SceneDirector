using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace SceneDirector.Services;

public sealed class GlobalHotkeyService : IDisposable
{
    private const int WmHotkey = 0x0312;
    private const uint ModAlt = 0x0001;
    private const uint ModControl = 0x0002;
    private const uint ModShift = 0x0004;
    private const uint ModWin = 0x0008;
    private const uint VkF1 = 0x70;
    private const uint VkEscape = 0x1B;
    private const uint VkOem3 = 0xC0;
    private const uint VkTab = 0x09;
    private const uint VkReturn = 0x0D;
    private const uint VkSpace = 0x20;
    private const uint VkPageUp = 0x21;
    private const uint VkPageDown = 0x22;
    private const uint VkEnd = 0x23;
    private const uint VkHome = 0x24;
    private const uint VkLeft = 0x25;
    private const uint VkUp = 0x26;
    private const uint VkRight = 0x27;
    private const uint VkDown = 0x28;
    private const uint VkInsert = 0x2D;
    private const uint VkDelete = 0x2E;

    private readonly HwndSource _source;
    private readonly Dictionary<int, Action> _handlers = [];
    private int _nextId = 1000;
    private bool _disposed;

    public GlobalHotkeyService(Window window)
    {
        var handle = new WindowInteropHelper(window).EnsureHandle();
        _source = HwndSource.FromHwnd(handle) ?? throw new InvalidOperationException("无法创建快捷键窗口句柄。");
        _source.AddHook(WndProc);
    }

    public IReadOnlyList<string> ReplaceBindings(IEnumerable<(string Shortcut, Action Handler)> bindings)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ClearBindings();
        var failures = new List<string>();
        foreach (var binding in bindings)
        {
            if (!TryParse(binding.Shortcut, out var modifiers, out var virtualKey) ||
                !RegisterHotKey(_source.Handle, _nextId, modifiers, virtualKey))
            {
                failures.Add(binding.Shortcut);
                continue;
            }

            _handlers[_nextId++] = binding.Handler;
        }
        return failures;
    }

    public static bool IsValidShortcut(string shortcut)
    {
        if (!TryParse(shortcut, out var modifiers, out _)) return false;
        var key = shortcut.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)[^1];
        return (modifiers & (ModControl | ModAlt | ModWin)) != 0 &&
               !key.Equals("esc", StringComparison.OrdinalIgnoreCase) &&
               !key.Equals("escape", StringComparison.OrdinalIgnoreCase);
    }

    public static bool AreEquivalent(string first, string second) =>
        TryParse(first, out var firstModifiers, out var firstKey) &&
        TryParse(second, out var secondModifiers, out var secondKey) &&
        firstModifiers == secondModifiers && firstKey == secondKey;

    private void ClearBindings()
    {
        foreach (var id in _handlers.Keys.ToArray()) UnregisterHotKey(_source.Handle, id);
        _handlers.Clear();
    }

    private static bool TryParse(string shortcut, out uint modifiers, out uint virtualKey)
    {
        modifiers = 0;
        virtualKey = 0;
        if (string.IsNullOrWhiteSpace(shortcut)) return false;

        var parts = shortcut.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2) return false;
        var key = parts[^1];
        if (key.Equals("esc", StringComparison.OrdinalIgnoreCase) || key.Equals("escape", StringComparison.OrdinalIgnoreCase))
            virtualKey = VkEscape;
        else if (key.Equals("`", StringComparison.OrdinalIgnoreCase) ||
                 key.Equals("backtick", StringComparison.OrdinalIgnoreCase) ||
                 key.Equals("oem_3", StringComparison.OrdinalIgnoreCase))
            virtualKey = VkOem3;
        else
        {
            var named = key.ToLowerInvariant() switch
            {
                "enter" or "return" => VkReturn,
                "tab" => VkTab,
                "space" => VkSpace,
                "pageup" or "pgup" => VkPageUp,
                "pagedown" or "pgdn" => VkPageDown,
                "end" => VkEnd,
                "home" => VkHome,
                "left" => VkLeft,
                "up" => VkUp,
                "right" => VkRight,
                "down" => VkDown,
                "insert" or "ins" => VkInsert,
                "delete" or "del" => VkDelete,
                _ => 0u
            };
            if (named != 0)
                virtualKey = named;
            else if (key.Length == 1 && char.IsAsciiLetterOrDigit(key[0]))
                virtualKey = char.ToUpperInvariant(key[0]);
            else
            {
                if (!key.StartsWith('F') || !int.TryParse(key[1..], out var functionKey) || functionKey is < 1 or > 12)
                    return false;
                virtualKey = VkF1 + (uint)(functionKey - 1);
            }
        }

        foreach (var part in parts[..^1])
        {
            modifiers |= part.ToLowerInvariant() switch
            {
                "ctrl" or "control" => ModControl,
                "alt" => ModAlt,
                "shift" => ModShift,
                "win" or "windows" => ModWin,
                _ => 0
            };
            if (part.Equals("ctrl", StringComparison.OrdinalIgnoreCase) || part.Equals("control", StringComparison.OrdinalIgnoreCase) ||
                part.Equals("alt", StringComparison.OrdinalIgnoreCase) || part.Equals("shift", StringComparison.OrdinalIgnoreCase) ||
                part.Equals("win", StringComparison.OrdinalIgnoreCase) || part.Equals("windows", StringComparison.OrdinalIgnoreCase))
                continue;
            return false;
        }
        return modifiers != 0;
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
        if (_disposed) return;
        ClearBindings();
        _source.RemoveHook(WndProc);
        // HwndSource belongs to the WPF Window; never dispose it here.
        _disposed = true;
    }

    [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}
