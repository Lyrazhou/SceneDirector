using System.Windows;
using System.Windows.Input;
using SceneDirector.Models;
using SceneDirector.Services;
using MessageBox = System.Windows.MessageBox;

namespace SceneDirector;

public partial class AppSettingsWindow : Window
{
    private readonly IReadOnlyList<string> _sceneShortcuts;
    private readonly AppSettings _originalSettings;
    private readonly IReadOnlyList<AudioOutputOption> _audioOptions;
    private readonly Action<AudioOutputOption>? _testAudio;
    public AppSettings? Result { get; private set; }

    public AppSettingsWindow(AppSettings settings, IReadOnlyList<string> sceneShortcuts,
        IReadOnlyList<AudioOutputOption>? audioOptions = null, Action<AudioOutputOption>? testAudio = null)
    {
        InitializeComponent();
        _originalSettings = settings;
        _sceneShortcuts = sceneShortcuts;
        _audioOptions = audioOptions ?? new List<AudioOutputOption>
        {
            new("auto", string.Empty, "系统默认（自动选择）")
        };
        _testAudio = testAudio;
        BlackoutShortcutBox.Text = settings.BlackoutShortcut;
        ReturnShortcutBox.Text = settings.ReturnToDirectorShortcut;
        ToolboxShortcutBox.Text = settings.ToolboxShortcut;
        SpotlightShortcutBox.Text = settings.SpotlightShortcut;
        MarkerShortcutBox.Text = settings.MarkerShortcut;
        MarkerClearShortcutBox.Text = settings.MarkerClearShortcut;
        CaptureScreenShortcutBox.Text = settings.CaptureScreenShortcut;
        PushPreviewShortcutBox.Text = settings.PushPreviewShortcut;
        ShowSceneTitleCheck.IsChecked = settings.ShowSceneTitle;
        TitleSecondsSlider.Value = Math.Clamp(settings.SceneTitleSeconds, 1, 30);
        TransitionSlider.Value = Math.Clamp(settings.SafeBackgroundTransitionSeconds, 0, 30);
        SpotlightRadiusSlider.Value = Math.Clamp(settings.SpotlightRadius, 40, 800);
        SpotlightDimSlider.Value = Math.Clamp(settings.SpotlightDimOpacity, 0.15, 0.95);
        MarkerColorBox.Text = settings.MarkerColor;
        MarkerThicknessSlider.Value = Math.Clamp(settings.MarkerThickness, 1, 30);
        MarkerTempSlider.Value = Math.Clamp(settings.MarkerTemporarySeconds, 1, 30);
        ScreenshotFolderBox.Text = settings.ScreenshotFolder;
        var displays = FullscreenWindowService.ListDisplays();
        DisplayList.ItemsSource = displays;
        DisplayList.SelectedItem = displays.FirstOrDefault(display =>
            string.Equals(display.DeviceName, settings.PresentationMonitorDeviceName, StringComparison.OrdinalIgnoreCase))
            ?? displays.FirstOrDefault(display => display.IsPrimary);
        AudioOutputCombo.ItemsSource = _audioOptions;
        AudioOutputCombo.SelectedItem = _audioOptions.FirstOrDefault(option =>
            string.Equals(option.Module, settings.AudioOutputModule, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(option.DeviceId, settings.AudioOutputDevice, StringComparison.OrdinalIgnoreCase))
            ?? _audioOptions[0];
    }

    private void TestAudioButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (AudioOutputCombo.SelectedItem is not AudioOutputOption option)
            return;
        if (_testAudio is null)
        {
            AudioTestHint.Text = "当前无法测试音频输出。";
            return;
        }
        AudioTestHint.Text = $"正在测试：{option.DisplayName}";
        _testAudio(option);
    }

    private void TransitionSlider_OnValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (TransitionValueText is not null)
            TransitionValueText.Text = $"{Math.Round(e.NewValue, 1):F1} 秒";
    }

    private void TitleSecondsSlider_OnValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (TitleSecondsValueText is not null)
            TitleSecondsValueText.Text = $"{Math.Round(e.NewValue, 1):F1} 秒";
    }

    private void SpotlightRadiusSlider_OnValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (SpotlightRadiusValueText is not null)
            SpotlightRadiusValueText.Text = $"{Math.Round(e.NewValue)} px";
    }

    private void SpotlightDimSlider_OnValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (SpotlightDimValueText is not null)
            SpotlightDimValueText.Text = $"调暗 {Math.Round(e.NewValue * 100)}%";
    }

    private void MarkerThicknessSlider_OnValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (MarkerThicknessValueText is not null)
            MarkerThicknessValueText.Text = $"{Math.Round(e.NewValue)} px";
    }

    private void MarkerTempSlider_OnValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (MarkerTempValueText is not null)
            MarkerTempValueText.Text = $"{Math.Round(e.NewValue, 1):F1} 秒";
    }

    private void MarkerColorPreset_OnClick(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: string color })
            MarkerColorBox.Text = color;
    }

    private void BrowseScreenshotFolder_OnClick(object sender, RoutedEventArgs e)
    {
        using var dialog = new System.Windows.Forms.FolderBrowserDialog
        {
            Description = "选择截屏保存文件夹",
            UseDescriptionForTitle = true,
            SelectedPath = ScreenshotFolderBox.Text
        };
        if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
            ScreenshotFolderBox.Text = dialog.SelectedPath;
    }

    private void ShortcutBox_OnPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        e.Handled = true;
        if (sender is not System.Windows.Controls.TextBox box) return;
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
        return key switch
        {
            Key.Oem3 => "`",
            Key.Enter => "Enter",
            Key.Tab => "Tab",
            Key.Space => "Space",
            Key.Home => "Home",
            Key.End => "End",
            Key.PageUp => "PageUp",
            Key.PageDown => "PageDown",
            Key.Insert => "Insert",
            Key.Delete => "Delete",
            Key.Left => "Left",
            Key.Up => "Up",
            Key.Right => "Right",
            Key.Down => "Down",
            _ => null
        };
    }

    private static bool IsValidColor(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        try
        {
            return System.Windows.Media.ColorConverter.ConvertFromString(text.Trim()) is System.Windows.Media.Color;
        }
        catch (FormatException)
        {
            return false;
        }
        catch (NotSupportedException)
        {
            return false;
        }
    }

    private void SaveButton_OnClick(object sender, RoutedEventArgs e)
    {
        var blackout = BlackoutShortcutBox.Text.Trim();
        var returnShortcut = ReturnShortcutBox.Text.Trim();
        var toolbox = ToolboxShortcutBox.Text.Trim();
        var spotlight = SpotlightShortcutBox.Text.Trim();
        var marker = MarkerShortcutBox.Text.Trim();
        var markerClear = MarkerClearShortcutBox.Text.Trim();
        var captureScreen = CaptureScreenShortcutBox.Text.Trim();
        var pushPreview = PushPreviewShortcutBox.Text.Trim();
        var shortcuts = new[] { blackout, returnShortcut, toolbox, spotlight, marker, markerClear, captureScreen, pushPreview };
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
            MessageBox.Show(this, "黑场、返回导播台和工具箱快捷键不能相同。", "快捷键冲突", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        var duplicate = _sceneShortcuts.FirstOrDefault(shortcut =>
            shortcuts.Any(candidate => GlobalHotkeyService.AreEquivalent(shortcut, candidate)));
        if (duplicate is not null)
        {
            MessageBox.Show(this, $"快捷键“{duplicate}”已绑定到场景，请先修改场景快捷键。", "快捷键冲突", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var markerColor = MarkerColorBox.Text.Trim();
        if (!IsValidColor(markerColor))
        {
            MessageBox.Show(this, "画笔颜色格式无效。请使用 #RRGGBB 或 #AARRGGBB，例如 #FFFF4500。",
                "画笔颜色无效", MessageBoxButton.OK, MessageBoxImage.Warning);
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
            MarkerClearShortcut = markerClear,
            CaptureScreenShortcut = captureScreen,
            PushPreviewShortcut = pushPreview,
            ShowSceneTitle = ShowSceneTitleCheck.IsChecked == true,
            SceneTitleSeconds = Math.Round(TitleSecondsSlider.Value, 1),
            PresentationMonitorDeviceName = (DisplayList.SelectedItem as DisplayInfo)?.DeviceName ?? string.Empty,
            SpotlightRadius = Math.Round(SpotlightRadiusSlider.Value),
            SpotlightDimOpacity = Math.Round(SpotlightDimSlider.Value, 2),
            MarkerColor = markerColor.ToUpperInvariant(),
            MarkerThickness = Math.Round(MarkerThicknessSlider.Value),
            MarkerTemporarySeconds = Math.Round(MarkerTempSlider.Value, 1),
            ScreenshotFolder = ScreenshotFolderBox.Text.Trim(),
            AudioOutputModule = (AudioOutputCombo.SelectedItem as AudioOutputOption)?.Module ?? "auto",
            AudioOutputDevice = (AudioOutputCombo.SelectedItem as AudioOutputOption)?.DeviceId ?? string.Empty,
            AudioOutputDeviceName = (AudioOutputCombo.SelectedItem as AudioOutputOption)?.DisplayName ?? "系统默认"
        };
        DialogResult = true;
    }
}
