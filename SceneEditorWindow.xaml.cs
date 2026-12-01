using System.IO;
using System.Windows;
using Microsoft.Win32;
using SceneDirector.Models;
using SceneDirector.Services;
using MessageBox = System.Windows.MessageBox;
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;

namespace SceneDirector;

public partial class SceneEditorWindow : Window
{
    private string? _editingSceneId;
    private string _externalWindowProcessName = string.Empty;
    private string _selectedWindowTitle = string.Empty;

    public SceneDefinition? Result { get; private set; }
    public bool DeleteRequested { get; private set; }
    public string? OriginalSceneId => _editingSceneId;

    public SceneEditorWindow(SceneDefinition? scene)
    {
        InitializeComponent();
        SourceKindList.ItemsSource = Enum.GetValues<SceneSourceKind>();
        if (scene is not null) LoadScene(scene);
        else StartNewShortcut();
        UpdateSourceOptions();
    }

    private void LoadScene(SceneDefinition scene)
    {
        _editingSceneId = scene.Id;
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
        DeleteButton.IsEnabled = true;
        SaveButton.Content = "保存修改";
    }

    private void CreateShortcut_OnClick(object sender, RoutedEventArgs e) => StartNewShortcut();

    private void StartNewShortcut()
    {
        _editingSceneId = null;
        _externalWindowProcessName = string.Empty;
        _selectedWindowTitle = string.Empty;
        ShortcutBox.Clear();
        NameBox.Clear();
        SourceBox.Clear();
        DescriptionBox.Clear();
        SourceKindList.SelectedItem = SceneSourceKind.Placeholder;
        VolumeSlider.Value = 1.0;
        ContinuePlaybackCheck.IsChecked = false;
        VideoAudioBusCheck.IsChecked = true;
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
        if (BrowseButton is null || SourceKindList is null) return;

        var isLocalMedia = SourceKindList.SelectedItem is SceneSourceKind.LocalMedia;
        var isImage = SourceKindList.SelectedItem is SceneSourceKind.Image;
        var isExternalWindow = SourceKindList.SelectedItem is SceneSourceKind.ExternalWindow;
        var extension = Path.GetExtension(SourceBox.Text.Trim()).ToLowerInvariant();
        var isAudio = isLocalMedia && IsAudioExtension(extension);
        var isVideo = isLocalMedia && IsVideoExtension(extension);

        BrowseButton.IsEnabled = isLocalMedia || isImage;
        WindowPickButton.IsEnabled = isExternalWindow;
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
    }

    private void PlaybackOptions_OnChanged(object sender, RoutedEventArgs e) => UpdateSourceOptions();

    private void VolumeSlider_OnValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (VolumeValueText is not null) VolumeValueText.Text = $"{(int)Math.Round(e.NewValue * 100)}%";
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

    private void SaveButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(ShortcutBox.Text) || string.IsNullOrWhiteSpace(NameBox.Text))
        {
            MessageBox.Show(this, "快捷键和场景名称不能为空。", "无法保存", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (!GlobalHotkeyService.IsValidShortcut(ShortcutBox.Text.Trim()))
        {
            MessageBox.Show(this, "快捷键格式无效。可使用 Ctrl、Alt、Shift 或 Windows 键与 F1-F12、字母、数字或反引号组合；Esc 保留为系统按键。", "快捷键格式无效", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (SourceKindList.SelectedItem is not SceneSourceKind sourceKind)
        {
            MessageBox.Show(this, "请选择场景来源类型。", "无法保存", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if ((sourceKind is SceneSourceKind.LocalMedia or SceneSourceKind.Url or SceneSourceKind.ExternalWindow or SceneSourceKind.Image) && string.IsNullOrWhiteSpace(SourceBox.Text))
        {
            MessageBox.Show(this, "该场景来源需要填写资源路径、URL 或窗口标题。", "无法保存", MessageBoxButton.OK, MessageBoxImage.Warning);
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
            ContinueAudioOnSceneSwitch = sourceKind == SceneSourceKind.LocalMedia && IsAudioFile(SourceBox.Text) && ContinuePlaybackCheck.IsChecked == true,
            ContinueVideoOnSceneSwitch = sourceKind == SceneSourceKind.LocalMedia && IsVideoFile(SourceBox.Text) && ContinuePlaybackCheck.IsChecked == true,
            VideoAudioToBus = VideoAudioBusCheck.IsChecked == true,
            ExternalWindowProcessName = sourceKind == SceneSourceKind.ExternalWindow ? _externalWindowProcessName : string.Empty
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
