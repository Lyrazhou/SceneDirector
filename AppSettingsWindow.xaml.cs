using System.Windows;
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

    private void SaveButton_OnClick(object sender, RoutedEventArgs e)
    {
        var blackout = BlackoutShortcutBox.Text.Trim();
        var returnShortcut = ReturnShortcutBox.Text.Trim();
        if (!GlobalHotkeyService.IsValidShortcut(blackout) || !GlobalHotkeyService.IsValidShortcut(returnShortcut))
        {
            MessageBox.Show(this,
                "快捷键格式无效。请使用 Ctrl、Alt、Shift 或 Windows 键与 F1-F12、字母、数字或反引号键组合。",
                "快捷键格式无效", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (GlobalHotkeyService.AreEquivalent(blackout, returnShortcut))
        {
            MessageBox.Show(this, "黑场快捷键与返回导播台快捷键不能相同。", "快捷键冲突", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        var duplicate = _sceneShortcuts.FirstOrDefault(shortcut =>
            GlobalHotkeyService.AreEquivalent(shortcut, blackout) || GlobalHotkeyService.AreEquivalent(shortcut, returnShortcut));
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
            PresentationMonitorDeviceName = (DisplayList.SelectedItem as DisplayInfo)?.DeviceName ?? string.Empty
        };
        DialogResult = true;
    }
}
