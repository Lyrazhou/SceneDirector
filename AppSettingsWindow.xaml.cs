using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SceneDirector.Models;
using SceneDirector.Services;
using MessageBox = System.Windows.MessageBox;

namespace SceneDirector;

public partial class AppSettingsWindow : Window
{
    private readonly IReadOnlyList<string> _sceneShortcuts;
    private readonly AppSettings _originalSettings;
    public AppSettings? Result { get; private set; }

    public AppSettingsWindow(AppSettings settings, IReadOnlyList<string> sceneShortcuts)
    {
        InitializeComponent();
        _originalSettings = settings;
        _sceneShortcuts = sceneShortcuts;
        BlackoutShortcutBox.Text = settings.BlackoutShortcut;
        ReturnShortcutBox.Text = settings.ReturnToDirectorShortcut;
        ToolboxShortcutBox.Text = settings.ToolboxShortcut;
        SpotlightShortcutBox.Text = settings.SpotlightShortcut;
        MarkerShortcutBox.Text = settings.MarkerShortcut;
        CaptureScreenShortcutBox.Text = settings.CaptureScreenShortcut;
        TransitionSlider.Value = Math.Clamp(settings.SafeBackgroundTransitionSeconds, 0, 30);
        var displays = FullscreenWindowService.ListDisplays();
        DisplayList.ItemsSource = displays;
        DisplayList.SelectedItem = displays.FirstOrDefault(display =>
            string.Equals(display.DeviceName, settings.PresentationMonitorDeviceName, StringComparison.OrdinalIgnoreCase))
            ?? displays.FirstOrDefault(display => display.IsPrimary);
    }

    private void TransitionSlider_OnValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (TransitionValueText is not null)
            TransitionValueText.Text = $"{Math.Round(e.NewValue, 1):F1} 秒";
    }

    private void ShortcutBox_OnPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        e.Handled = true;
        if (sender is not TextBox box) return;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.Back or Key.Delete)
        {
            box.Clear();
            return;
        }
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or
            Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
            return;

        var modifiers = Keyboard.Modifiers;
        if ((modifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows | ModifierKeys.Shift)) == ModifierKeys.None)
            return;
        var keyName = FormatKey(key);
        if (keyName is null) return;
        var parts = new List<string>();
        if ((modifiers & ModifierKeys.Control) != 0) parts.Add("Ctrl");
        if ((modifiers & ModifierKeys.Alt) != 0) parts.Add("Alt");
        if ((modifiers & ModifierKeys.Shift) != 0) parts.Add("Shift");
        if ((modifiers & ModifierKeys.Windows) != 0) parts.Add("Win");
        parts.Add(keyName);
        box.Text = string.Join(" + ", parts);
        box.CaretIndex = box.Text.Length;
    }

    private static string? FormatKey(Key key)
    {
        if (key is >= Key.A and <= Key.Z) return key.ToString();
        if (key is >= Key.D0 and <= Key.D9) return key.ToString()[1..];
        if (key is >= Key.F1 and <= Key.F12) return key.ToString();
        if (key == Key.Oem3) return "`";
        return null;
    }

    private void SaveButton_OnClick(object sender, RoutedEventArgs e)
    {
        var blackout = BlackoutShortcutBox.Text.Trim();
        var returnShortcut = ReturnShortcutBox.Text.Trim();
        var toolbox = ToolboxShortcutBox.Text.Trim();
        var spotlight = SpotlightShortcutBox.Text.Trim();
        var marker = MarkerShortcutBox.Text.Trim();
        var captureScreen = CaptureScreenShortcutBox.Text.Trim();
        var shortcuts = new[] { blackout, returnShortcut, toolbox, spotlight, marker, captureScreen };
        if (shortcuts.Any(shortcut => !GlobalHotkeyService.IsValidShortcut(shortcut)))
        {
            MessageBox.Show(this,
                "快捷键格式无效。请使用 Ctrl、Alt、Shift 或 Windows 键与 F1-F12、字母、数字或反引号键组合。",
                "快捷键格式无效", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        var hasDuplicateBuiltIn = false;
        for (var i = 0; i < shortcuts.Length && !hasDuplicateBuiltIn; i++)
        for (var j = i + 1; j < shortcuts.Length; j++)
            if (GlobalHotkeyService.AreEquivalent(shortcuts[i], shortcuts[j]))
            {
                hasDuplicateBuiltIn = true;
                break;
            }
        if (hasDuplicateBuiltIn)
        {
            MessageBox.Show(this, "黑场、返回导播台和工具快捷键不能相同。", "快捷键冲突", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        var duplicate = _sceneShortcuts.FirstOrDefault(shortcut =>
            shortcuts.Any(candidate => GlobalHotkeyService.AreEquivalent(shortcut, candidate)));
        if (duplicate is not null)
        {
            MessageBox.Show(this, $"快捷键“{duplicate}”已绑定到场景，请先修改场景快捷键。", "快捷键冲突", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        Result = new AppSettings
        {
            SafeBackgroundPath = _originalSettings.SafeBackgroundPath,
            SafeBackgroundTransitionSeconds = Math.Round(TransitionSlider.Value, 1),
            BlackoutShortcut = blackout,
            ReturnToDirectorShortcut = returnShortcut,
            ToolboxShortcut = toolbox,
            SpotlightShortcut = spotlight,
            MarkerShortcut = marker,
            CaptureScreenShortcut = captureScreen,
            PresentationMonitorDeviceName = (DisplayList.SelectedItem as DisplayInfo)?.DeviceName ?? string.Empty
        };
        DialogResult = true;
    }
}
