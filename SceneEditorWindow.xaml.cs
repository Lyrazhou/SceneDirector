using System.Windows;
using Microsoft.Win32;
using SceneDirector.Models;
using SceneDirector.Services;

namespace SceneDirector;

public partial class SceneEditorWindow : Window
{
    private string? _editingSceneId;
    public SceneDefinition? Result { get; private set; }
    public bool DeleteRequested { get; private set; }
    public string? OriginalSceneId => _editingSceneId;

    public SceneEditorWindow(SceneDefinition? scene)
    {
        InitializeComponent();
        SourceKindList.ItemsSource = Enum.GetValues<SceneSourceKind>();
        if (scene is not null) LoadScene(scene);
        else StartNewShortcut();
        UpdateBrowseState();
    }

    private void LoadScene(SceneDefinition scene)
    {
        _editingSceneId = scene.Id;
        ShortcutBox.Text = scene.Shortcut;
        NameBox.Text = scene.Name;
        SourceKindList.SelectedItem = scene.SourceKind;
        SourceBox.Text = scene.Source;
        DescriptionBox.Text = scene.Description;
        DeleteButton.IsEnabled = true;
        SaveButton.Content = "保存修改";
    }

    private void CreateShortcut_OnClick(object sender, RoutedEventArgs e) => StartNewShortcut();

    private void StartNewShortcut()
    {
        _editingSceneId = null;
        ShortcutBox.Clear();
        NameBox.Clear();
        SourceBox.Clear();
        DescriptionBox.Clear();
        SourceKindList.SelectedItem = SceneSourceKind.Placeholder;
        DeleteButton.IsEnabled = false;
        SaveButton.Content = "创建快捷键";
        ShortcutBox.Focus();
    }

    private void SourceKindList_OnSelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        UpdateBrowseState();
    }

    private void UpdateBrowseState()
    {
        if (BrowseButton is not null) BrowseButton.IsEnabled = SourceKindList.SelectedItem is SceneSourceKind.LocalMedia;
    }

    private void BrowseButton_OnClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "选择场景媒体文件",
            Filter = "媒体文件|*.mp4;*.mkv;*.avi;*.mov;*.wmv;*.mp3;*.wav;*.aac;*.m4a;*.wma;*.flac|所有文件|*.*"
        };
        if (dialog.ShowDialog(this) == true) SourceBox.Text = dialog.FileName;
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
            MessageBox.Show(this, "当前仅支持 Ctrl、Alt、Shift 或 Windows 键与 F1-F12 组合，例如 Ctrl + Shift + F6。", "快捷键格式无效", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (SourceKindList.SelectedItem is not SceneSourceKind sourceKind)
        {
            MessageBox.Show(this, "请选择场景来源类型。", "无法保存", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if ((sourceKind is SceneSourceKind.LocalMedia or SceneSourceKind.Url or SceneSourceKind.ExternalWindow) && string.IsNullOrWhiteSpace(SourceBox.Text))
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
            DescriptionBox.Text.Trim());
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
}
