using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using SceneDirector.Models;
using SceneDirector.Services;

namespace SceneDirector;

public partial class MainWindow : Window
{
    private readonly GlobalHotkeyService _hotkeys;
    private readonly SceneStore _sceneStore = new();
    private readonly ExternalWindowService _externalWindows = new();
    private AppSettings _appSettings = new();
    private SceneDefinition? _activeAudioScene;
    private SceneDefinition? _currentScene;
    private bool _isPresentationMode;
    private bool _isBlackout;
    private Rect _windowedBounds;
    private WindowState _windowedState;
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
        _appSettings = _sceneStore.LoadSettings();
        LoadSafeBackground();
        SceneList.ItemsSource = _scenes;
        _hotkeys = new GlobalHotkeyService(this);
        if (_scenes.Count > 0) SceneList.SelectedIndex = 0;
        RegisterHotkeys();
        Closed += (_, _) => _hotkeys.Dispose();
    }

    private void RegisterHotkeys()
    {
        var bindings = new List<(string Shortcut, Action Handler)>();
        bindings.Add(("Ctrl + Esc", () => Dispatcher.BeginInvoke(new Action(ToggleBlackout))));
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
            _sceneStore.SaveSettings(_appSettings);
            StatusText.Text = "场景配置已保存到本机用户配置目录。";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            MessageBox.Show(this, $"保存场景配置失败：{ex.Message}", "保存失败", MessageBoxButton.OK, MessageBoxImage.Error);
            StatusText.Text = "保存失败，请检查配置目录权限或磁盘空间。";
        }
    }

    private void SetSafeBackground_OnClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "选择常驻保底背景图片",
            Filter = "图片文件|*.png;*.jpg;*.jpeg;*.bmp;*.gif|所有文件|*.*"
        };
        if (dialog.ShowDialog(this) != true) return;
        _appSettings.SafeBackgroundPath = dialog.FileName;
        LoadSafeBackground();
        try
        {
            _sceneStore.SaveSettings(_appSettings);
            StatusText.Text = $"保底背景已设置：{Path.GetFileName(dialog.FileName)}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            MessageBox.Show(this, $"保存背景设置失败：{ex.Message}", "设置失败", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void ClearSafeBackground_OnClick(object sender, RoutedEventArgs e)
    {
        _appSettings.SafeBackgroundPath = string.Empty;
        LoadSafeBackground();
        try
        {
            _sceneStore.SaveSettings(_appSettings);
            StatusText.Text = "已清除自定义背景，恢复默认底色。";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            MessageBox.Show(this, $"保存背景设置失败：{ex.Message}", "设置失败", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void LoadSafeBackground()
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(_appSettings.SafeBackgroundPath) && File.Exists(_appSettings.SafeBackgroundPath))
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.UriSource = new Uri(_appSettings.SafeBackgroundPath, UriKind.Absolute);
                bitmap.EndInit();
                SafeBackgroundImage.Source = bitmap;
                SafeBackgroundImage.Visibility = Visibility.Visible;
                SafeBackgroundText.Visibility = Visibility.Collapsed;
                return;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or UriFormatException or NotSupportedException)
        {
            StatusText.Text = $"保底背景无法加载：{ex.Message}";
        }

        SafeBackgroundImage.Source = null;
        SafeBackgroundImage.Visibility = Visibility.Collapsed;
        SafeBackgroundText.Visibility = Visibility.Visible;
    }

    private void UpdateBackgroundVisibility()
    {
        var hasImage = SafeBackgroundImage.Source is not null;
        SafeBackgroundImage.Visibility = hasImage ? Visibility.Visible : Visibility.Collapsed;
        SafeBackgroundText.Visibility = hasImage ? Visibility.Collapsed : Visibility.Visible;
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
            _sceneStore.ExportProfile(dialog.FileName, Path.GetFileNameWithoutExtension(dialog.FileName), _scenes, _appSettings.SafeBackgroundPath);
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
            var profile = _sceneStore.ImportProfileDocument(dialog.FileName);
            if (profile.Scenes is not { Count: > 0 })
                throw new InvalidDataException("Profile 中没有可导入的场景。");
            var imported = profile.Scenes;
            _scenes.Clear();
            _scenes.AddRange(imported);
            _appSettings.SafeBackgroundPath = string.IsNullOrWhiteSpace(profile.SafeBackground) || profile.SafeBackground == "未设置"
                ? string.Empty
                : profile.SafeBackground;
            LoadSafeBackground();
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
        _windowedState = WindowState;
        _windowedBounds = WindowState == WindowState.Maximized ? RestoreBounds : new Rect(Left, Top, Width, Height);
        HeaderDock.Visibility = Visibility.Collapsed;
        SceneSidebar.Visibility = Visibility.Collapsed;
        FooterStatus.Visibility = Visibility.Collapsed;
        PreviewHeader.Visibility = Visibility.Collapsed;
        StatusText.Visibility = Visibility.Collapsed;
        MediaFrame.Margin = new Thickness(0);
        MediaFrame.CornerRadius = new CornerRadius(0);
        MediaFrame.BorderThickness = new Thickness(0);
        PreviewPanel.Background = System.Windows.Media.Brushes.Black;
        MainContentGrid.ColumnDefinitions[0].Width = new GridLength(0);
        MainContentGrid.ColumnDefinitions[1].Width = new GridLength(0);
        Grid.SetColumn(PreviewPanel, 0);
        Grid.SetColumnSpan(PreviewPanel, 3);
        PreviewPanel.Padding = new Thickness(0);
        RootLayout.Margin = new Thickness(0);
        PresentationOverlay.Visibility = Visibility.Visible;
        WindowStyle = WindowStyle.None;
        WindowState = WindowState.Normal;
        Topmost = true;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            FullscreenWindowService.CoverCurrentMonitor(this);
            PresentationOverlay.Focus();
        }));
        StatusText.Text = "全屏演示中 · 按 Esc 返回导播台";
    }

    private void Window_OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || !_isPresentationMode) return;
        _isBlackout = false;
        BlackoutOverlay.Visibility = Visibility.Collapsed;
        _isPresentationMode = false;
        PresentationOverlay.Visibility = Visibility.Collapsed;
        HeaderDock.Visibility = Visibility.Visible;
        SceneSidebar.Visibility = Visibility.Visible;
        FooterStatus.Visibility = Visibility.Visible;
        PreviewHeader.Visibility = Visibility.Visible;
        StatusText.Visibility = Visibility.Visible;
        MediaFrame.Margin = new Thickness(0, 22, 0, 22);
        MediaFrame.CornerRadius = new CornerRadius(8);
        MediaFrame.BorderThickness = new Thickness(1);
        PreviewPanel.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(17, 26, 36));
        MainContentGrid.ColumnDefinitions[0].Width = new GridLength(310);
        MainContentGrid.ColumnDefinitions[1].Width = new GridLength(20);
        Grid.SetColumn(PreviewPanel, 2);
        Grid.SetColumnSpan(PreviewPanel, 1);
        PreviewPanel.Padding = new Thickness(24);
        RootLayout.Margin = new Thickness(24);
        Topmost = false;
        WindowState = WindowState.Normal;
        WindowStyle = WindowStyle.SingleBorderWindow;
        Left = _windowedBounds.Left;
        Top = _windowedBounds.Top;
        Width = _windowedBounds.Width;
        Height = _windowedBounds.Height;
        if (_windowedState == WindowState.Maximized) WindowState = WindowState.Maximized;
        Activate();
        e.Handled = true;
    }

    private void SceneList_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (SceneList.SelectedItem is SceneDefinition scene) ActivateScene(scene);
    }

    private void Blackout_OnClick(object sender, RoutedEventArgs e) => ToggleBlackout();

    private void ToggleBlackout()
    {
        if (!_isBlackout)
        {
            _isBlackout = true;
            StopCurrentMedia(stopAllAudio: true);
            BlackoutOverlay.Visibility = Visibility.Visible;
            StatusText.Text = "黑场输出中 · Ctrl + Esc 或场景快捷键恢复";
            return;
        }

        _isBlackout = false;
        BlackoutOverlay.Visibility = Visibility.Collapsed;
        if (_currentScene is not null) ActivateScene(_currentScene);
        else StatusText.Text = "黑场已关闭";
    }

    private async void ActivateScene(SceneDefinition scene)
    {
        _currentScene = scene;
        _isBlackout = false;
        BlackoutOverlay.Visibility = Visibility.Collapsed;
        SceneTitle.Text = scene.Name;
        SceneMeta.Text = $"{scene.SourceKind} · {scene.Source} · {scene.Description}";
        PresentationSceneTitle.Text = scene.Name;
        StatusText.Text = $"已调度：{scene.Name} · {scene.Shortcut}";
        StopCurrentMedia(scene);
        switch (scene.SourceKind)
        {
            case SceneSourceKind.ExternalWindow:
                var activated = _externalWindows.TryActivate(scene.Source);
                StatusText.Text = activated
                    ? $"已激活外部窗口：{scene.Source} · {scene.Shortcut}"
                    : $"未找到外部窗口：{scene.Source} · 可在设置中修改匹配标题";
                break;
            case SceneSourceKind.LocalMedia:
                PlayLocalMedia(scene);
                break;
            case SceneSourceKind.Image:
                ShowSceneImage(scene.Source);
                break;
            case SceneSourceKind.Text:
                TextSurface.Text = scene.Source;
                TextSurface.Visibility = Visibility.Visible;
                SafeBackgroundText.Visibility = Visibility.Collapsed;
                break;
            case SceneSourceKind.Url:
                await NavigateToUrl(scene);
                break;
        }
        if (_currentScene?.Id != scene.Id || _isBlackout) return;
        OverlayText.Text = scene.Name;
        TitleOverlay.Visibility = Visibility.Visible;
        await Task.Delay(TimeSpan.FromSeconds(5));
        if (OverlayText.Text == scene.Name) TitleOverlay.Visibility = Visibility.Collapsed;
    }

    private void StopCurrentMedia(SceneDefinition? nextScene = null, bool stopAllAudio = false)
    {
        VideoSurface.Stop();
        VideoSurface.Source = null;
        VideoSurface.Visibility = Visibility.Collapsed;
        ImageSurface.Visibility = Visibility.Collapsed;
        TextSurface.Visibility = Visibility.Collapsed;
        if (WebSurface.CoreWebView2 is not null) WebSurface.CoreWebView2.Stop();
        WebSurface.Visibility = Visibility.Collapsed;

        var incomingAudio = nextScene?.SourceKind == SceneSourceKind.LocalMedia && IsAudioFile(nextScene.Source);
        if (stopAllAudio || incomingAudio || (_activeAudioScene is not null && !_activeAudioScene.ContinueAudioOnSceneSwitch))
        {
            AudioPlayer.Stop();
            AudioPlayer.Source = null;
            _activeAudioScene = null;
        }
        UpdateBackgroundVisibility();
    }

    private static bool IsAudioFile(string source) =>
        new[] { ".mp3", ".wav", ".aac", ".m4a", ".wma", ".flac" }
            .Contains(Path.GetExtension(source).ToLowerInvariant());

    private void PlayLocalMedia(SceneDefinition scene)
    {
        try
        {
            var path = Path.GetFullPath(scene.Source);
            if (!File.Exists(path))
            {
                StatusText.Text = $"找不到媒体文件：{path}";
                return;
            }

            var mediaUri = new Uri(path, UriKind.Absolute);
            if (IsAudioFile(path))
            {
                AudioPlayer.Source = mediaUri;
                AudioPlayer.Volume = Math.Clamp(scene.Volume, 0, 1);
                AudioPlayer.Play();
                _activeAudioScene = scene;
                StatusText.Text = $"后台播放音频：{path}";
                return;
            }

            VideoSurface.Source = mediaUri;
            VideoSurface.Volume = Math.Clamp(scene.Volume, 0, 1);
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

    private void ShowSceneImage(string source)
    {
        try
        {
            var path = Path.GetFullPath(source);
            if (!File.Exists(path))
            {
                StatusText.Text = $"找不到图片文件：{path}";
                return;
            }
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.UriSource = new Uri(path, UriKind.Absolute);
            bitmap.EndInit();
            ImageSurface.Source = bitmap;
            ImageSurface.Visibility = Visibility.Visible;
            SafeBackgroundText.Visibility = Visibility.Collapsed;
            StatusText.Text = $"显示图片：{path}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or UriFormatException or NotSupportedException)
        {
            StatusText.Text = $"图片加载失败：{ex.Message}";
        }
    }

    private async Task NavigateToUrl(SceneDefinition scene)
    {
        var source = scene.Source;
        if (!Uri.TryCreate(source, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
        {
            StatusText.Text = $"URL 无效：{source}";
            return;
        }

        try
        {
            await WebSurface.EnsureCoreWebView2Async();
            if (_currentScene?.Id != scene.Id || _isBlackout) return;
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
