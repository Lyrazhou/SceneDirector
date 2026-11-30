using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using SceneDirector.Models;
using SceneDirector.Services;

namespace SceneDirector;

public partial class MainWindow : Window
{
    private readonly GlobalHotkeyService _hotkeys;
    private readonly SceneStore _sceneStore = new();
    private readonly ExternalWindowService _externalWindows = new();
    private bool _isPresentationMode;
    private readonly List<SceneDefinition> _scenes =
    [
        new("ppt-a", "PPT-A", "Ctrl + Shift + F1", SceneSourceKind.ExternalWindow, "PowerPoint 窗口", "切换到已打开的 PPT-A"),
        new("ppt-b", "PPT-B", "Ctrl + Shift + F2", SceneSourceKind.ExternalWindow, "PowerPoint 窗口", "切换到已打开的 PPT-B"),
        new("music", "音乐播放", "Ctrl + Shift + F3", SceneSourceKind.LocalMedia, "music.mp3", "后台播放音频，保持当前画面"),
        new("web", "后台网页", "Ctrl + Shift + F4", SceneSourceKind.ExternalWindow, "浏览器窗口", "切换到已经打开的网页"),
        new("video", "视频片段", "Ctrl + Shift + F5", SceneSourceKind.LocalMedia, "video.mp4", "播放本地视频内容")
    ];

    public MainWindow()
    {
        InitializeComponent();
        var savedScenes = _sceneStore.LoadOrCreate(_scenes);
        _scenes.Clear();
        _scenes.AddRange(savedScenes);
        SceneList.ItemsSource = _scenes;
        _hotkeys = new GlobalHotkeyService(this);
        RegisterHotkeys();
        if (_scenes.Count > 0) SceneList.SelectedIndex = 0;
        Closed += (_, _) => _hotkeys.Dispose();
    }

    private void RegisterHotkeys()
    {
        var bindings = new List<(string Shortcut, Action Handler)>();
        foreach (var scene in _scenes)
        {
            var current = scene;
            bindings.Add((current.Shortcut, () => Dispatcher.BeginInvoke(new Action(() => ActivateScene(current)))));
        }

        var failures = _hotkeys.ReplaceBindings(bindings);
        if (failures.Count > 0)
            StatusText.Text = $"快捷键无法注册（格式错误或被占用）：{string.Join("、", failures)}";
    }

    private void SaveConfiguration_OnClick(object sender, RoutedEventArgs e) => SaveConfiguration();

    private void SaveConfiguration()
    {
        try
        {
            _sceneStore.Save(_scenes);
            StatusText.Text = "场景配置已保存到本机用户配置目录。";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            MessageBox.Show(this, $"保存场景配置失败：{ex.Message}", "保存失败", MessageBoxButton.OK, MessageBoxImage.Error);
            StatusText.Text = "保存失败，请检查配置目录权限或磁盘空间。";
        }
    }

    private void Settings_OnClick(object sender, RoutedEventArgs e)
    {
        if (SceneList.SelectedItem is not SceneDefinition scene)
        {
            MessageBox.Show(this, "请先从左侧选择一个快捷键。", "快捷键设置", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        EditScene(scene);
    }

    private void CreateShortcut_OnClick(object sender, RoutedEventArgs e) => EditScene(null);

    private void EditSelectedScene_OnClick(object sender, RoutedEventArgs e)
    {
        if (SceneList.SelectedItem is SceneDefinition scene) EditScene(scene);
    }

    private void SceneList_OnPreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is not DependencyObject source) return;
        if (ItemsControl.ContainerFromElement(SceneList, source) is ListBoxItem item)
            SceneList.SelectedItem = item.DataContext;
    }

    private void EditScene(SceneDefinition? scene)
    {
        var editor = new SceneEditorWindow(scene) { Owner = this };
        if (editor.ShowDialog() != true) return;

        if (editor.DeleteRequested && editor.OriginalSceneId is { } deleteId)
        {
            var deleteIndex = _scenes.FindIndex(item => item.Id == deleteId);
            if (deleteIndex < 0) return;
            _scenes.RemoveAt(deleteIndex);
            RefreshSceneList(Math.Min(deleteIndex, _scenes.Count - 1));
            RegisterHotkeys();
            SaveConfiguration();
            StatusText.Text = "已删除快捷键及对应场景。";
            return;
        }

        if (editor.Result is not SceneDefinition updated) return;
        var duplicate = _scenes.FirstOrDefault(item =>
            item.Id != editor.OriginalSceneId &&
            string.Equals(item.Shortcut, updated.Shortcut, StringComparison.OrdinalIgnoreCase));
        if (duplicate is not null)
        {
            MessageBox.Show(this, $"快捷键“{updated.Shortcut}”已绑定到场景“{duplicate.Name}”，请使用其他快捷键。", "快捷键重复", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var existingIndex = editor.OriginalSceneId is null ? -1 : _scenes.FindIndex(item => item.Id == editor.OriginalSceneId);
        if (existingIndex >= 0) _scenes[existingIndex] = updated;
        else
        {
            _scenes.Add(updated);
            existingIndex = _scenes.Count - 1;
        }

        RefreshSceneList(existingIndex);
        RegisterHotkeys();
        SaveConfiguration();
        StatusText.Text = editor.OriginalSceneId is null
            ? $"已创建快捷键：{updated.Shortcut} · {updated.Name}"
            : $"快捷键场景已更新：{updated.Shortcut} · {updated.Name}";
    }

    private void RefreshSceneList(int selectedIndex)
    {
        SceneList.ItemsSource = null;
        SceneList.ItemsSource = _scenes;
        if (_scenes.Count == 0)
        {
            SceneTitle.Text = "尚未选择场景";
            SceneMeta.Text = string.Empty;
            return;
        }
        SceneList.SelectedIndex = Math.Clamp(selectedIndex, 0, _scenes.Count - 1);
    }

    private void ExportProfile_OnClick(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Title = "导出 SceneDirector Profile",
            Filter = "SceneDirector Profile (*.sdp)|*.sdp|JSON 文件 (*.json)|*.json",
            FileName = "我的展示方案.sdp"
        };
        if (dialog.ShowDialog() != true) return;
        try
        {
            _sceneStore.ExportProfile(dialog.FileName, Path.GetFileNameWithoutExtension(dialog.FileName), _scenes);
            StatusText.Text = $"Profile 已导出：{dialog.FileName}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, $"Profile 导出失败：{ex.Message}", "导出失败", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ImportProfile_OnClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "加载 SceneDirector Profile",
            Filter = "SceneDirector Profile (*.sdp)|*.sdp|JSON 文件 (*.json)|*.json"
        };
        if (dialog.ShowDialog() != true) return;
        try
        {
            var imported = _sceneStore.ImportProfile(dialog.FileName);
            _scenes.Clear();
            _scenes.AddRange(imported);
            RefreshSceneList(0);
            RegisterHotkeys();
            SaveConfiguration();
            StatusText.Text = $"Profile 已加载：{dialog.FileName}";
        }
        catch (Exception ex) when (ex is IOException or JsonException or InvalidDataException)
        {
            MessageBox.Show(this, ex.Message, "Profile 加载失败", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void StartPresentation_OnClick(object sender, RoutedEventArgs e)
    {
        _isPresentationMode = true;
        HeaderDock.Visibility = Visibility.Collapsed;
        SceneSidebar.Visibility = Visibility.Collapsed;
        FooterStatus.Visibility = Visibility.Collapsed;
        MainContentGrid.ColumnDefinitions[0].Width = new GridLength(0);
        MainContentGrid.ColumnDefinitions[1].Width = new GridLength(0);
        Grid.SetColumn(PreviewPanel, 0);
        Grid.SetColumnSpan(PreviewPanel, 3);
        PreviewPanel.Padding = new Thickness(0);
        RootLayout.Margin = new Thickness(0);
        PresentationOverlay.Visibility = Visibility.Visible;
        WindowStyle = WindowStyle.None;
        WindowState = WindowState.Maximized;
        Topmost = true;
        PresentationOverlay.Focus();
        StatusText.Text = "全屏演示中 · 按 Esc 返回导播台";
    }

    private void Window_OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || !_isPresentationMode) return;
        _isPresentationMode = false;
        PresentationOverlay.Visibility = Visibility.Collapsed;
        HeaderDock.Visibility = Visibility.Visible;
        SceneSidebar.Visibility = Visibility.Visible;
        FooterStatus.Visibility = Visibility.Visible;
        MainContentGrid.ColumnDefinitions[0].Width = new GridLength(310);
        MainContentGrid.ColumnDefinitions[1].Width = new GridLength(20);
        Grid.SetColumn(PreviewPanel, 2);
        Grid.SetColumnSpan(PreviewPanel, 1);
        PreviewPanel.Padding = new Thickness(24);
        RootLayout.Margin = new Thickness(24);
        Topmost = false;
        WindowStyle = WindowStyle.SingleBorderWindow;
        WindowState = WindowState.Normal;
        Activate();
        e.Handled = true;
    }

    private void SceneList_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (SceneList.SelectedItem is SceneDefinition scene) ActivateScene(scene);
    }

    private async void ActivateScene(SceneDefinition scene)
    {
        SceneTitle.Text = scene.Name;
        SceneMeta.Text = $"{scene.SourceKind} · {scene.Source} · {scene.Description}";
        PresentationSceneTitle.Text = scene.Name;
        StatusText.Text = $"已调度：{scene.Name} · {scene.Shortcut}";
        StopCurrentMedia();
        switch (scene.SourceKind)
        {
            case SceneSourceKind.ExternalWindow:
                var activated = _externalWindows.TryActivate(scene.Source);
                StatusText.Text = activated
                    ? $"已激活外部窗口：{scene.Source} · {scene.Shortcut}"
                    : $"未找到外部窗口：{scene.Source} · 可在设置中修改匹配标题";
                break;
            case SceneSourceKind.LocalMedia:
                PlayLocalMedia(scene.Source);
                break;
            case SceneSourceKind.Url:
                await NavigateToUrl(scene.Source);
                break;
        }
        OverlayText.Text = scene.Name;
        TitleOverlay.Visibility = Visibility.Visible;
        await Task.Delay(TimeSpan.FromSeconds(5));
        if (OverlayText.Text == scene.Name) TitleOverlay.Visibility = Visibility.Collapsed;
    }

    private void StopCurrentMedia()
    {
        VideoSurface.Stop();
        AudioPlayer.Stop();
        VideoSurface.Source = null;
        AudioPlayer.Source = null;
        VideoSurface.Visibility = Visibility.Collapsed;
        WebSurface.Visibility = Visibility.Collapsed;
        SafeBackgroundText.Visibility = Visibility.Visible;
    }

    private void PlayLocalMedia(string source)
    {
        try
        {
            var path = Path.GetFullPath(source);
            if (!File.Exists(path))
            {
                StatusText.Text = $"找不到媒体文件：{path}";
                return;
            }

            var mediaUri = new Uri(path, UriKind.Absolute);
            var extension = Path.GetExtension(path).ToLowerInvariant();
            var audioExtensions = new[] { ".mp3", ".wav", ".aac", ".m4a", ".wma", ".flac" };
            if (audioExtensions.Contains(extension))
            {
                AudioPlayer.Source = mediaUri;
                AudioPlayer.Volume = 1.0;
                AudioPlayer.Play();
                StatusText.Text = $"后台播放音频：{path}";
                return;
            }

            VideoSurface.Source = mediaUri;
            VideoSurface.Visibility = Visibility.Visible;
            SafeBackgroundText.Visibility = Visibility.Collapsed;
            VideoSurface.Play();
            StatusText.Text = $"播放视频：{path}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or UriFormatException or ArgumentException)
        {
            StatusText.Text = $"媒体文件打开失败：{ex.Message}";
        }
    }

    private async Task NavigateToUrl(string source)
    {
        if (!Uri.TryCreate(source, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
        {
            StatusText.Text = $"URL 无效：{source}";
            return;
        }

        try
        {
            await WebSurface.EnsureCoreWebView2Async();
            WebSurface.Visibility = Visibility.Visible;
            SafeBackgroundText.Visibility = Visibility.Collapsed;
            WebSurface.CoreWebView2.Navigate(uri.ToString());
            StatusText.Text = $"加载网页：{uri}";
        }
        catch (Exception ex)
        {
            StatusText.Text = $"网页加载失败：{ex.Message}；请确认已安装 WebView2 Runtime";
        }
    }
}
