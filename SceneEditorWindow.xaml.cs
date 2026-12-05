using System.IO;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;
using SceneDirector.Models;
using SceneDirector.Services;
using MessageBox = System.Windows.MessageBox;
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;

namespace SceneDirector;

public sealed class SceneOption(string id, string name)
{
    public string Id { get; } = id;
    public string Name { get; } = name;
    public string Display => $"{Id} · {Name}";
}

public sealed class SceneAspectRatioOption(SceneAspectRatio ratio, string display)
{
    public SceneAspectRatio Ratio { get; } = ratio;
    public string Display { get; } = display;

    public static IReadOnlyList<SceneAspectRatioOption> All { get; } =
    [
        new(SceneAspectRatio.Ratio16x9, "16:9 横屏（默认）"),
        new(SceneAspectRatio.Ratio4x3, "4:3 标准"),
        new(SceneAspectRatio.Ratio9x16, "9:16 竖屏"),
        new(SceneAspectRatio.Ratio1x1, "1:1 方形"),
        new(SceneAspectRatio.FollowSource, "按素材原始比例（图片/视频）")
    ];
}

public partial class SceneEditorWindow : Window
{
    private readonly IReadOnlyList<SceneDefinition> _allScenes;
    private string? _editingSceneId;
    private string _nextSceneId = string.Empty;
    private string _externalWindowProcessName = string.Empty;
    private string _selectedWindowTitle = string.Empty;

    public SceneDefinition? Result { get; private set; }
    public bool DeleteRequested { get; private set; }
    public string? OriginalSceneId => _editingSceneId;

    public SceneEditorWindow(SceneDefinition? scene, IReadOnlyList<SceneDefinition> allScenes)
    {
        _allScenes = allScenes;
        InitializeComponent();
        SourceKindList.ItemsSource = Enum.GetValues<SceneSourceKind>();
        AspectRatioList.ItemsSource = SceneAspectRatioOption.All;
        if (scene is not null) LoadScene(scene);
        else StartNewShortcut();
        UpdateSourceOptions();
    }

    private void LoadScene(SceneDefinition scene)
    {
        _editingSceneId = scene.Id;
        SceneIdBox.Text = scene.Id;
        ShortcutBox.Text = scene.Shortcut;
        NameBox.Text = scene.Name;
        SourceKindList.SelectedItem = scene.SourceKind;
        SourceBox.Text = scene.Source;
        _externalWindowProcessName = scene.ExternalWindowProcessName;
        _selectedWindowTitle = scene.Source;
        DescriptionBox.Text = scene.Description;
        VolumeSlider.Value = Math.Clamp(scene.Volume, 0, 1);
        ContinuePlaybackCheck.IsChecked = scene.SourceKind switch
        {
            SceneSourceKind.LocalMedia when IsAudioFile(scene.Source) => scene.ContinueAudioOnSceneSwitch,
            SceneSourceKind.LocalMedia when IsVideoFile(scene.Source) => scene.ContinueVideoOnSceneSwitch,
            _ => false
        };
        VideoAudioBusCheck.IsChecked = scene.VideoAudioToBus;
        AutoAdvanceCheck.IsChecked = scene.AutoAdvance;
        _nextSceneId = scene.NextSceneId;
        TextOverlayCheck.IsChecked = scene.TextOverlay;
        TextMarkdownCheck.IsChecked = scene.TextMarkdown;
        TextColorBox.Text = scene.TextColor;
        TextFontSizeSlider.Value = Math.Clamp(scene.TextFontSize, 12, 120);
        AspectRatioList.SelectedItem = SceneAspectRatioOption.All
            .FirstOrDefault(option => option.Ratio == scene.AspectRatio) ?? SceneAspectRatioOption.All[0];
        DeleteButton.IsEnabled = true;
        SaveButton.Content = "保存修改";
    }

    private void CreateShortcut_OnClick(object sender, RoutedEventArgs e) => StartNewShortcut();

    private void StartNewShortcut()
    {
        _editingSceneId = null;
        _nextSceneId = string.Empty;
        _externalWindowProcessName = string.Empty;
        _selectedWindowTitle = string.Empty;
        SceneIdBox.Text = "保存后生成";
        ShortcutBox.Clear();
        NameBox.Clear();
        SourceBox.Clear();
        DescriptionBox.Clear();
        SourceKindList.SelectedItem = SceneSourceKind.Placeholder;
        VolumeSlider.Value = 1.0;
        ContinuePlaybackCheck.IsChecked = false;
        VideoAudioBusCheck.IsChecked = true;
        AutoAdvanceCheck.IsChecked = false;
        TextOverlayCheck.IsChecked = false;
        TextMarkdownCheck.IsChecked = false;
        TextColorBox.Text = "#FFFFFFFF";
        TextFontSizeSlider.Value = 36;
        AspectRatioList.SelectedItem = SceneAspectRatioOption.All[0];
        DeleteButton.IsEnabled = false;
        SaveButton.Content = "创建快捷键";
        UpdateSourceOptions();
        ShortcutBox.Focus();
    }

    private void SourceKindList_OnSelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e) => UpdateSourceOptions();

    private void SourceBox_OnTextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        if (!string.Equals(SourceBox.Text, _selectedWindowTitle, StringComparison.Ordinal))
            _externalWindowProcessName = string.Empty;
        UpdateSourceOptions();
    }

    private void UpdateSourceOptions()
    {
        if (BrowseButton is null || SourceKindList is null || AutoAdvanceCheck is null || AspectRatioList is null) return;

        var isLocalMedia = SourceKindList.SelectedItem is SceneSourceKind.LocalMedia;
        var isImage = SourceKindList.SelectedItem is SceneSourceKind.Image;
        var isExternalWindow = SourceKindList.SelectedItem is SceneSourceKind.ExternalWindow;
        var isText = SourceKindList.SelectedItem is SceneSourceKind.Text;
        var extension = Path.GetExtension(SourceBox.Text.Trim()).ToLowerInvariant();
        var isAudio = isLocalMedia && IsAudioExtension(extension);
        var isVideo = isLocalMedia && IsVideoExtension(extension);

        BrowseButton.IsEnabled = isLocalMedia || isImage;
        WindowPickButton.IsEnabled = isExternalWindow;
        if (!isImage && !isVideo && AspectRatioList.SelectedItem is SceneAspectRatioOption { Ratio: SceneAspectRatio.FollowSource })
            AspectRatioList.SelectedItem = SceneAspectRatioOption.All[0];
        VolumeSlider.IsEnabled = isLocalMedia;
        ContinuePlaybackCheck.IsEnabled = isAudio || isVideo;
        ContinuePlaybackCheck.Content = isAudio
            ? "切换到其他场景时继续播放此音乐"
            : isVideo
                ? "切换到其他场景时继续播放此视频"
                : "切换到其他场景时继续播放";
        VideoAudioBusCheck.IsEnabled = isVideo && ContinuePlaybackCheck.IsChecked == true;
        if (!isAudio && !isVideo) ContinuePlaybackCheck.IsChecked = false;
        if (!isVideo) VideoAudioBusCheck.IsChecked = true;

        AutoAdvanceCheck.IsEnabled = isAudio || isVideo;
        if (!isAudio && !isVideo) AutoAdvanceCheck.IsChecked = false;
        NextSceneList.IsEnabled = AutoAdvanceCheck.IsChecked == true && (isAudio || isVideo);
        RefreshNextSceneOptions();

        TextOverlayCheck.IsEnabled = isText;
        TextMarkdownCheck.IsEnabled = isText;
        TextColorBox.IsEnabled = isText;
        TextFontSizeSlider.IsEnabled = isText;
        if (!isText)
        {
            TextOverlayCheck.IsChecked = false;
            TextMarkdownCheck.IsChecked = false;
        }
    }

    private void RefreshNextSceneOptions()
    {
        if (NextSceneList is null || SourceKindList is null) return;
        var selectedId = (NextSceneList.SelectedItem as SceneOption)?.Id ?? _nextSceneId;
        var isLocalMedia = SourceKindList.SelectedItem is SceneSourceKind.LocalMedia;
        var extension = Path.GetExtension(SourceBox.Text.Trim()).ToLowerInvariant();
        var isAudio = isLocalMedia && IsAudioExtension(extension);
        var isVideo = isLocalMedia && IsVideoExtension(extension);

        var options = new List<SceneOption>();
        if (isAudio)
            options.AddRange(_allScenes
                .Where(item => item.IsAudioScene && item.Id != _editingSceneId)
                .Select(item => new SceneOption(item.Id, item.Name)));
        else if (isVideo)
            options.AddRange(_allScenes
                .Where(item => !item.IsAudioScene && item.Id != _editingSceneId)
                .Select(item => new SceneOption(item.Id, item.Name)));

        NextSceneList.ItemsSource = options;
        NextSceneList.SelectedItem = options.FirstOrDefault(option => option.Id == selectedId);
        if (NextSceneList.SelectedItem is null && options.Count > 0 && AutoAdvanceCheck.IsChecked == true)
            NextSceneList.SelectedIndex = 0;
    }

    private void PlaybackOptions_OnChanged(object sender, RoutedEventArgs e) => UpdateSourceOptions();

    private void VolumeSlider_OnValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (VolumeValueText is not null) VolumeValueText.Text = $"{(int)Math.Round(e.NewValue * 100)}%";
    }

    private void TextFontSizeSlider_OnValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (TextFontSizeValueText is not null) TextFontSizeValueText.Text = $"{Math.Round(e.NewValue)} px";
    }

    private void TextColorPreset_OnClick(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: string color })
            TextColorBox.Text = color;
    }

    private void BrowseButton_OnClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "选择场景媒体文件",
            Filter = "支持的文件|*.mp4;*.mkv;*.avi;*.mov;*.wmv;*.mp3;*.wav;*.aac;*.m4a;*.wma;*.flac;*.jpg;*.jpeg;*.png;*.bmp;*.gif|所有文件|*.*"
        };
        if (dialog.ShowDialog(this) == true) SourceBox.Text = dialog.FileName;
    }

    private void WindowPickButton_OnClick(object sender, RoutedEventArgs e)
    {
        var picker = new WindowPickerWindow { Owner = this };
        if (picker.ShowDialog() != true || picker.SelectedWindow is not { } selected) return;

        SourceKindList.SelectedItem = SceneSourceKind.ExternalWindow;
        _selectedWindowTitle = selected.Title;
        SourceBox.Text = selected.Title;
        _externalWindowProcessName = selected.ProcessName;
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
        if (string.IsNullOrWhiteSpace(ShortcutBox.Text) || string.IsNullOrWhiteSpace(NameBox.Text))
        {
            MessageBox.Show(this, "快捷键和场景名称不能为空。", "无法保存", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (!GlobalHotkeyService.IsValidShortcut(ShortcutBox.Text.Trim()))
        {
            MessageBox.Show(this, "快捷键格式无效。可使用 Ctrl、Alt、Shift 或 Windows 键与 F1-F12、字母、数字、Enter、Tab 等组合；Esc 保留为系统按键。", "快捷键格式无效", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (SourceKindList.SelectedItem is not SceneSourceKind sourceKind)
        {
            MessageBox.Show(this, "请选择场景来源类型。", "无法保存", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if ((sourceKind is SceneSourceKind.LocalMedia or SceneSourceKind.Url or SceneSourceKind.ExternalWindow or SceneSourceKind.Image or SceneSourceKind.Text) && string.IsNullOrWhiteSpace(SourceBox.Text))
        {
            MessageBox.Show(this, "该场景来源需要填写资源路径、URL、窗口标题或文字内容。", "无法保存", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var extension = Path.GetExtension(SourceBox.Text.Trim()).ToLowerInvariant();
        var isAudio = sourceKind == SceneSourceKind.LocalMedia && IsAudioExtension(extension);
        var isVideo = sourceKind == SceneSourceKind.LocalMedia && IsVideoExtension(extension);
        var isImage = sourceKind == SceneSourceKind.Image;
        var aspectRatio = (AspectRatioList.SelectedItem as SceneAspectRatioOption)?.Ratio
                          ?? SceneAspectRatio.Ratio16x9;
        if (aspectRatio == SceneAspectRatio.FollowSource && !isImage && !isVideo)
            aspectRatio = SceneAspectRatio.Ratio16x9;
        var autoAdvance = AutoAdvanceCheck.IsChecked == true && (isAudio || isVideo);
        var nextSceneId = autoAdvance ? (NextSceneList.SelectedItem as SceneOption)?.Id ?? string.Empty : string.Empty;
        if (autoAdvance && string.IsNullOrWhiteSpace(nextSceneId))
        {
            MessageBox.Show(this, "已开启自动下一场景，请选择下一场景 ID。", "下一场景无效", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var textColor = TextColorBox.Text.Trim();
        if (sourceKind == SceneSourceKind.Text && !IsValidColor(textColor))
        {
            MessageBox.Show(this, "文字颜色格式无效，请使用 #RRGGBB 或 #AARRGGBB。", "文字颜色无效", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        Result = new SceneDefinition(
            _editingSceneId ?? Guid.NewGuid().ToString("N"),
            NameBox.Text.Trim(),
            ShortcutBox.Text.Trim(),
            sourceKind,
            SourceBox.Text.Trim(),
            DescriptionBox.Text.Trim())
        {
            Volume = VolumeSlider.Value,
            ContinueAudioOnSceneSwitch = isAudio && ContinuePlaybackCheck.IsChecked == true,
            ContinueVideoOnSceneSwitch = isVideo && ContinuePlaybackCheck.IsChecked == true,
            VideoAudioToBus = VideoAudioBusCheck.IsChecked == true,
            ExternalWindowProcessName = sourceKind == SceneSourceKind.ExternalWindow ? _externalWindowProcessName : string.Empty,
            AutoAdvance = autoAdvance,
            NextSceneId = nextSceneId,
            TextOverlay = sourceKind == SceneSourceKind.Text && TextOverlayCheck.IsChecked == true,
            TextMarkdown = sourceKind == SceneSourceKind.Text && TextMarkdownCheck.IsChecked == true,
            TextColor = sourceKind == SceneSourceKind.Text ? textColor.ToUpperInvariant() : "#FFFFFFFF",
            TextFontSize = sourceKind == SceneSourceKind.Text ? Math.Round(TextFontSizeSlider.Value) : 36,
            AspectRatio = aspectRatio
        };
        DialogResult = true;
    }

    private void DeleteButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (_editingSceneId is null) return;
        var answer = MessageBox.Show(this,
            $"确定删除快捷键“{ShortcutBox.Text}”及其场景“{NameBox.Text}”吗？此操作会从当前配置中移除该项。",
            "确认删除快捷键", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        if (answer != MessageBoxResult.Yes) return;
        DeleteRequested = true;
        DialogResult = true;
    }

    private static bool IsAudioFile(string source) => IsAudioExtension(Path.GetExtension(source).ToLowerInvariant());
    private static bool IsVideoFile(string source) => IsVideoExtension(Path.GetExtension(source).ToLowerInvariant());
    private static bool IsAudioExtension(string extension) => new[] { ".mp3", ".wav", ".aac", ".m4a", ".wma", ".flac" }.Contains(extension);
    private static bool IsVideoExtension(string extension) => new[] { ".mp4", ".mkv", ".avi", ".mov", ".wmv", ".m4v" }.Contains(extension);
}
