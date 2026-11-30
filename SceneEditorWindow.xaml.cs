using System.Windows;
using Microsoft.Win32;
using SceneDirector.Models;

namespace SceneDirector;

public partial class SceneEditorWindow : Window
{
    public SceneDefinition? Result { get; private set; }

    public SceneEditorWindow(SceneDefinition scene)
    {
        InitializeComponent();
        SourceKindList.ItemsSource = Enum.GetValues<SceneSourceKind>();
        NameBox.Text = scene.Name;
        ShortcutBox.Text = scene.Shortcut;
        SourceKindList.SelectedItem = scene.SourceKind;
        SourceBox.Text = scene.Source;
        DescriptionBox.Text = scene.Description;
        UpdateBrowseState();
    }

    private void SourceKindList_OnSelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        UpdateBrowseState();
    }

    private void UpdateBrowseState()
    {
        BrowseButton.IsEnabled = SourceKindList.SelectedItem is SceneSourceKind.LocalMedia;
    }

    private void BrowseButton_OnClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "选择场景媒体文件",
            Filter = "媒体文件|*.mp4;*.mkv;*.avi;*.mov;*.wmv;*.mp3;*.wav;*.aac;*.m4a;*.wma|所有文件|*.*"
        };
        if (dialog.ShowDialog(this) == true) SourceBox.Text = dialog.FileName;
    }

    private void SaveButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(NameBox.Text) || string.IsNullOrWhiteSpace(ShortcutBox.Text))
        {
            MessageBox.Show(this, "场景名称和快捷键不能为空。", "无法保存", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (SourceKindList.SelectedItem is not SceneSourceKind sourceKind)
        {
            MessageBox.Show(this, "请选择场景来源类型。", "无法保存", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        Result = new SceneDefinition(
            Guid.NewGuid().ToString("N"),
            NameBox.Text.Trim(),
            ShortcutBox.Text.Trim(),
            sourceKind,
            SourceBox.Text.Trim(),
            DescriptionBox.Text.Trim());
        DialogResult = true;
    }
}
