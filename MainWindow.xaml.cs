using System.Windows;
using System.IO;
using System.Text.Json;
using System.Windows.Controls;
using Microsoft.Win32;
using SceneDirector.Models;
using SceneDirector.Services;

namespace SceneDirector;

public partial class MainWindow : Window
{
    private GlobalHotkeyService? _hotkeys;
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
        RegisterHotkeys();
        if (_scenes.Count > 0) SceneList.SelectedIndex = 0;
        Closed += (_, _) => _hotkeys?.Dispose();
    }

    private void RegisterHotkeys()
    {
        _hotkeys?.Dispose();
        _hotkeys = new GlobalHotkeyService(this);
        for (var i = 1; i <= _scenes.Count; i++)
        {
            var scene = _scenes[i - 1];
            _hotkeys.RegisterFunctionKey(i, () => Dispatcher.Invoke(() => ActivateScene(scene)));
        }
    }

    private void SaveConfiguration_OnClick(object sender, RoutedEventArgs e)
    {
        _sceneStore.Save(_scenes);
        StatusText.Text = "场景配置已保存到本机用户配置目录。";
    }

    private void Settings_OnClick(object sender, RoutedEventArgs e)
    {
        if (SceneList.SelectedItem is not SceneDefinition scene)
        {
            MessageBox.Show(this, "请先选择一个场景。", "场景设置", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var editor = new SceneEditorWindow(scene) { Owner = this };
        if (editor.ShowDialog() != true || editor.Result is not SceneDefinition updated) return;
        var index = _scenes.IndexOf(scene);
        if (index < 0) return;
        _scenes[index] = updated;
        SceneList.ItemsSource = null;
        SceneList.ItemsSource = _scenes;
        RegisterHotkeys();
        SceneList.SelectedIndex = index;
        _sceneStore.Save(_scenes);
        StatusText.Text = $"场景已更新：{updated.Name}";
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
        _sceneStore.ExportProfile(dialog.FileName, Path.GetFileNameWithoutExtension(dialog.FileName), _scenes);
        StatusText.Text = $"Profile 已导出：{dialog.FileName}";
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
            _scenes.Clear();
            _scenes.AddRange(_sceneStore.ImportProfile(dialog.FileName));
            SceneList.ItemsSource = null;
            SceneList.ItemsSource = _scenes;
            RegisterHotkeys();
            if (_scenes.Count > 0) SceneList.SelectedIndex = 0;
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

    private void Window_OnKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Escape && _isPresentationMode)
        {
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
    }

    private void SceneList_OnSelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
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
