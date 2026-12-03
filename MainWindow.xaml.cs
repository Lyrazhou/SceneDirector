using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using LibVLCSharp.Shared;
using LibVLCSharp.WPF;
using Microsoft.Win32;
using SceneDirector.Models;
using SceneDirector.Services;
using MediaPlayer = LibVLCSharp.Shared.MediaPlayer;
using MessageBox = System.Windows.MessageBox;
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;
using Path = System.IO.Path;
using SaveFileDialog = Microsoft.Win32.SaveFileDialog;
using WpfHorizontalAlignment = System.Windows.HorizontalAlignment;
using WpfVerticalAlignment = System.Windows.VerticalAlignment;

namespace SceneDirector;

public partial class MainWindow : Window
{
    private readonly GlobalHotkeyService _hotkeys;
    private readonly SceneStore _sceneStore = new();
    private readonly ExternalWindowService _externalWindows = new();
    private readonly LibVLC _libVlc;
    private AppSettings _appSettings = new();
    private SceneDefinition? _activeAudioScene;
    private MediaPlayer? _audioPlayer;
    private SceneDefinition? _activeVisualScene;
    private SceneDefinition? _currentScene;
    private SceneDefinition? _sceneHiddenForTransition;
    private readonly Dictionary<string, VideoPlayback> _videoPlayers = [];
    private int _activationSequence;
    private int _visualSequence;
    private IReadOnlyList<string> _hotkeyRegistrationFailures = Array.Empty<string>();
    private bool _isPresentationMode;
    private bool _isBlackout;
    private bool _spotlightEnabled;
    private bool _markerEnabled;
    private readonly DispatcherTimer _spotlightTimer;
    private readonly DispatcherTimer _markerTimer;
    private readonly List<(Polyline Stroke, DateTime ExpiresAt)> _temporaryStrokes = [];
    private Polyline? _activeMarkerStroke;
    private MouseButton? _activeMarkerButton;
    private bool _activeMarkerPermanent;
    private PresentationWindow? _presentationWindow;
    private bool _isReturningFromPresentation;
    private readonly List<SceneDefinition> _scenes =
    [
        new("ppt-a", "PPT-A", "Ctrl + Shift + F1", SceneSourceKind.ExternalWindow, "PowerPoint 窗口", "切换到已打开的 PPT-A"),
        new("ppt-b", "PPT-B", "Ctrl + Shift + F2", SceneSourceKind.ExternalWindow, "PowerPoint 窗口", "切换到已打开的 PPT-B"),
        new("music", "音乐播放", "Ctrl + Shift + F3", SceneSourceKind.LocalMedia, "music.mp3", "后台播放音频，保持当前画面"),
        new("web", "后台网页", "Ctrl + Shift + F4", SceneSourceKind.ExternalWindow, "浏览器窗口", "切换到已经打开的网页"),
        new("video", "视频片段", "Ctrl + Shift + F5", SceneSourceKind.LocalMedia, "video.mp4", "播放本地视频内容")
    ];

    private sealed class VideoPlayback(MediaPlayer player, VideoView view)
    {
        public MediaPlayer Player { get; } = player;
        public VideoView View { get; } = view;
    }

    public MainWindow()
    {
        InitializeComponent();
        _libVlc = new LibVLC("--no-video-title-show", "--quiet");
        _spotlightTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
        _spotlightTimer.Tick += (_, _) => UpdateSpotlightVisual();
        _markerTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        _markerTimer.Tick += (_, _) => ExpireTemporaryStrokes();
        var savedScenes = _sceneStore.LoadOrCreate(_scenes);
        _scenes.Clear();
        _scenes.AddRange(savedScenes);
        _appSettings = _sceneStore.LoadSettings();
        LoadSafeBackground();
        UpdateShortcutTooltips();
        SceneList.ItemsSource = _scenes;
        _hotkeys = new GlobalHotkeyService(this);
        if (_scenes.Count > 0) SceneList.SelectedIndex = 0;
        RegisterHotkeys();
        Closed += (_, _) =>
        {
            _isReturningFromPresentation = true;
            _presentationWindow?.Close();
            StopAllInternalMedia();
            _hotkeys.Dispose();
            _libVlc.Dispose();
        };
    }

    private void RegisterHotkeys()
    {
        var bindings = new List<(string Shortcut, Action Handler)>();
        bindings.Add((_appSettings.BlackoutShortcut, () => Dispatcher.BeginInvoke(new Action(ToggleBlackout))));
        bindings.Add((_appSettings.ReturnToDirectorShortcut, () => Dispatcher.BeginInvoke(new Action(ReturnToDirector))));
        bindings.Add((_appSettings.ToolboxShortcut, () => Dispatcher.BeginInvoke(new Action(ToggleToolbox))));
        bindings.Add((_appSettings.SpotlightShortcut, () => Dispatcher.BeginInvoke(new Action(ToggleSpotlight))));
        bindings.Add((_appSettings.MarkerShortcut, () => Dispatcher.BeginInvoke(new Action(ToggleMarker))));
        bindings.Add((_appSettings.MarkerClearShortcut, () => Dispatcher.BeginInvoke(new Action(ClearMarkerStrokes))));
        bindings.Add((_appSettings.CaptureScreenShortcut, () => Dispatcher.BeginInvoke(new Action(CaptureScreen))));
        foreach (var scene in _scenes)
        {
            var current = scene;
            bindings.Add((current.Shortcut, () => Dispatcher.BeginInvoke(new Action(() => ActivateScene(current)))));
        }

        _hotkeyRegistrationFailures = _hotkeys.ReplaceBindings(bindings);
        UpdateHotkeyFallbackButtons();
        if (_hotkeyRegistrationFailures.Count > 0)
            StatusText.Text = $"快捷键无法注册（可能被系统或其他程序占用）：{string.Join("、", _hotkeyRegistrationFailures)}";
    }

    private void SaveConfiguration_OnClick(object sender, RoutedEventArgs e) => SaveConfiguration();

    private void OpenAppSettings_OnClick(object sender, RoutedEventArgs e)
    {
        var dialog = new AppSettingsWindow(_appSettings, _scenes.Select(scene => scene.Shortcut).ToList()) { Owner = this };
        if (dialog.ShowDialog() != true || dialog.Result is not AppSettings settings) return;
        var previousSettings = _appSettings;
        _appSettings = settings;
        UpdateShortcutTooltips();
        RegisterHotkeys();
        if (_spotlightEnabled) UpdateSpotlightVisual();
        if (_hotkeyRegistrationFailures.Count > 0)
        {
            var failed = string.Join("、", _hotkeyRegistrationFailures);
            MessageBox.Show(this,
                $"以下快捷键无法注册，可能已被 Windows 或其他程序占用：\n{failed}\n\n本次设置不会保存，请返回设置窗口更换快捷键。",
                "快捷键冲突", MessageBoxButton.OK, MessageBoxImage.Warning);
            _appSettings = previousSettings;
            UpdateShortcutTooltips();
            RegisterHotkeys();
            return;
        }
        SaveConfiguration();
    }

    private void SaveConfiguration()
    {
        try
        {
            _sceneStore.Save(_scenes);
            _sceneStore.SaveSettings(_appSettings);
            StatusText.Text = _hotkeyRegistrationFailures.Count > 0
                ? $"配置已保存；快捷键无法注册（可能被系统或其他程序占用）：{string.Join("、", _hotkeyRegistrationFailures)}"
                : "场景配置已保存到本机用户配置目录。";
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

    private void UpdateShortcutTooltips()
    {
        BlackoutButton.ToolTip = $"黑场快捷键：{_appSettings.BlackoutShortcut}";
        StartPresentationButton.ToolTip = $"开始全屏演示；按 {_appSettings.ReturnToDirectorShortcut} 返回导播台";
        PresentationHint.Text = $"按 {_appSettings.ReturnToDirectorShortcut} 返回导播台";
        PresentationSpotlightButton.ToolTip = $"聚光灯：{_appSettings.SpotlightShortcut}";
        PresentationMarkerButton.ToolTip = $"记号笔：{_appSettings.MarkerShortcut}";
        ClearMarkerButton.ToolTip = $"清除全部标记：{_appSettings.MarkerClearShortcut}";
        PresentationClearMarkerButton.ToolTip = $"清除全部标记：{_appSettings.MarkerClearShortcut}";
        PresentationCaptureButton.ToolTip = $"截屏：{_appSettings.CaptureScreenShortcut}";
        PresentationBlackoutFallbackButton.ToolTip = $"快捷键 {_appSettings.BlackoutShortcut} 注册失败时的备用黑场按钮";
        PresentationReturnFallbackButton.ToolTip = $"快捷键 {_appSettings.ReturnToDirectorShortcut} 注册失败时的备用返回按钮";
        BlackoutReturnFallbackButton.ToolTip = $"快捷键 {_appSettings.ReturnToDirectorShortcut} 注册失败时，点击返回导播台";
    }

    private void UpdateHotkeyFallbackButtons()
    {
        var blackoutUnavailable = _hotkeyRegistrationFailures.Any(shortcut =>
            GlobalHotkeyService.AreEquivalent(shortcut, _appSettings.BlackoutShortcut));
        var returnUnavailable = _hotkeyRegistrationFailures.Any(shortcut =>
            GlobalHotkeyService.AreEquivalent(shortcut, _appSettings.ReturnToDirectorShortcut));
        PresentationBlackoutFallbackButton.Visibility = blackoutUnavailable ? Visibility.Visible : Visibility.Collapsed;
        PresentationReturnFallbackButton.Visibility = returnUnavailable ? Visibility.Visible : Visibility.Collapsed;
        BlackoutReturnFallbackButton.Visibility = returnUnavailable ? Visibility.Visible : Visibility.Collapsed;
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
            ReleaseSceneRuntime(_scenes[deleteIndex]);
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
            GlobalHotkeyService.AreEquivalent(item.Shortcut, updated.Shortcut));
        if (duplicate is not null)
        {
            MessageBox.Show(this, $"快捷键“{updated.Shortcut}”已绑定到场景“{duplicate.Name}”，请使用其他快捷键。", "快捷键重复", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        var utility = BuildUtilityShortcutBindings(_appSettings)
            .FirstOrDefault(item => GlobalHotkeyService.AreEquivalent(item.Shortcut, updated.Shortcut));
        if (utility.Shortcut is not null)
        {
            MessageBox.Show(this, $"该快捷键已用于“{utility.Owner}”，请选择其他组合键。", "快捷键重复", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var existingIndex = editor.OriginalSceneId is null ? -1 : _scenes.FindIndex(item => item.Id == editor.OriginalSceneId);
        if (existingIndex >= 0)
        {
            var previous = _scenes[existingIndex];
            if (previous.SourceKind != updated.SourceKind || !string.Equals(previous.Source, updated.Source, StringComparison.OrdinalIgnoreCase))
                ReleaseSceneRuntime(previous);
            _scenes[existingIndex] = updated;
        }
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

    private void ReleaseSceneRuntime(SceneDefinition scene)
    {
        if (_currentScene?.Id == scene.Id || _sceneHiddenForTransition?.Id == scene.Id)
            ++_activationSequence;
        if (_activeAudioScene?.Id == scene.Id) StopAudioPlayer();
        if (_videoPlayers.TryGetValue(scene.Id, out var player)) StopAndRemoveVideo(scene.Id, player);
        if (_activeVisualScene?.Id == scene.Id)
        {
            ImageSurface.Visibility = Visibility.Collapsed;
            TextSurface.Visibility = Visibility.Collapsed;
            WebSurface.Visibility = Visibility.Collapsed;
            if (WebSurface.CoreWebView2 is not null) WebSurface.CoreWebView2.Stop();
            _activeVisualScene = null;
        }
        if (_sceneHiddenForTransition?.Id == scene.Id) _sceneHiddenForTransition = null;
        if (_currentScene?.Id == scene.Id) _currentScene = null;
        UpdateBackgroundVisibility();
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
            _sceneStore.ExportProfile(dialog.FileName, Path.GetFileNameWithoutExtension(dialog.FileName), _scenes, _appSettings);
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
            ValidateProfileHotkeys(imported, profile.Settings);
            StopAllInternalMedia();
            _activeVisualScene = null;
            _currentScene = null;
            _scenes.Clear();
            _scenes.AddRange(imported);
            _appSettings = profile.Settings;
            if (_appSettings.SafeBackgroundPath == "未设置") _appSettings.SafeBackgroundPath = string.Empty;
            LoadSafeBackground();
            UpdateShortcutTooltips();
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

    private static List<(string Shortcut, string Owner)> BuildUtilityShortcutBindings(AppSettings settings) =>
    [
        (settings.BlackoutShortcut, "黑场"),
        (settings.ReturnToDirectorShortcut, "返回导播台"),
        (settings.ToolboxShortcut, "呼出工具栏"),
        (settings.SpotlightShortcut, "聚光灯"),
        (settings.MarkerShortcut, "记号笔"),
        (settings.MarkerClearShortcut, "清除标记"),
        (settings.CaptureScreenShortcut, "截屏")
    ];

    private static void ValidateProfileHotkeys(IReadOnlyList<SceneDefinition> scenes, AppSettings settings)
    {
        var used = BuildUtilityShortcutBindings(settings);
        foreach (var utility in used)
            if (!GlobalHotkeyService.IsValidShortcut(utility.Shortcut))
                throw new InvalidDataException($"Profile 中的{utility.Owner}快捷键无效：{utility.Shortcut}");

        for (var i = 0; i < used.Count; i++)
        for (var j = i + 1; j < used.Count; j++)
            if (GlobalHotkeyService.AreEquivalent(used[i].Shortcut, used[j].Shortcut))
                throw new InvalidDataException($"快捷键“{used[i].Shortcut}”同时绑定到“{used[i].Owner}”和“{used[j].Owner}”。");
        foreach (var scene in scenes)
        {
            if (!GlobalHotkeyService.IsValidShortcut(scene.Shortcut))
                throw new InvalidDataException($"场景“{scene.Name}”包含无效快捷键：{scene.Shortcut}");
            var duplicate = used.FirstOrDefault(item => GlobalHotkeyService.AreEquivalent(item.Shortcut, scene.Shortcut));
            if (duplicate.Owner is not null)
                throw new InvalidDataException($"快捷键“{scene.Shortcut}”与“{duplicate.Owner}”重复。");
            used.Add((scene.Shortcut, scene.Name));
        }
        if (GlobalHotkeyService.AreEquivalent(settings.BlackoutShortcut, settings.ReturnToDirectorShortcut))
            throw new InvalidDataException("黑场与返回导播台快捷键重复。");
    }

    private void StartPresentation_OnClick(object sender, RoutedEventArgs e)
    {
        if (_isPresentationMode) return;
        _isPresentationMode = true;
        _spotlightEnabled = false;
        _markerEnabled = false;
        PresentationToolboxPopup.IsOpen = false;
        _spotlightTimer.Stop();
        SpotlightLayer.Visibility = Visibility.Collapsed;
        SpotlightDimPath.Data = null;
        _markerTimer.Stop();
        _temporaryStrokes.Clear();
        _activeMarkerStroke = null;
        _activeMarkerButton = null;
        MarkerCanvas.Visibility = Visibility.Collapsed;
        MarkerCanvas.IsHitTestVisible = false;
        MarkerCanvas.Children.Clear();
        UpdateToolButtonLabels();

        _presentationWindow = new PresentationWindow { Owner = this, Topmost = true };
        _presentationWindow.OutputClosed += PresentationWindow_OnClosed;
        PreviewContentGrid.Children.Remove(MediaFrame);
        RootLayout.Children.Remove(PresentationOverlay);
        RootLayout.Children.Remove(BlackoutOverlay);
        _presentationWindow.OutputHost.Children.Add(MediaFrame);
        _presentationWindow.OutputHost.Children.Add(PresentationOverlay);
        _presentationWindow.OutputHost.Children.Add(BlackoutOverlay);
        MediaFrame.Margin = new Thickness(0);
        MediaFrame.CornerRadius = new CornerRadius(0);
        MediaFrame.BorderThickness = new Thickness(0);
        PreviewPanel.Visibility = Visibility.Collapsed;
        PresentationOverlay.Visibility = Visibility.Visible;
        BlackoutOverlay.Visibility = Visibility.Collapsed;
        _presentationWindow.Show();
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (_presentationWindow is null) return;
            FullscreenWindowService.CoverMonitor(_presentationWindow, _appSettings.PresentationMonitorDeviceName);
            SetPresentationOutputForScene(_activeVisualScene);
            PresentationOverlay.Focus();
        }));
        StatusText.Text = $"扩展屏展示中 · 主屏保留导播台 · 按 {_appSettings.ReturnToDirectorShortcut} 返回普通模式";
    }

    private void ReturnToDirector()
    {
        if (!_isPresentationMode) return;
        var restoreAfterBlackout = _isBlackout;
        _isBlackout = false;
        _isPresentationMode = false;
        PresentationToolboxPopup.IsOpen = false;
        PresentationOverlay.Visibility = Visibility.Collapsed;
        BlackoutOverlay.Visibility = Visibility.Collapsed;
        _spotlightEnabled = false;
        _markerEnabled = false;
        _spotlightTimer.Stop();
        SpotlightLayer.Visibility = Visibility.Collapsed;
        SpotlightDimPath.Data = null;
        _markerTimer.Stop();
        _temporaryStrokes.Clear();
        _activeMarkerStroke = null;
        _activeMarkerButton = null;
        MarkerCanvas.Visibility = Visibility.Collapsed;
        MarkerCanvas.IsHitTestVisible = false;
        MarkerCanvas.Children.Clear();
        UpdateToolButtonLabels();

        _isReturningFromPresentation = true;
        if (_presentationWindow is not null)
        {
            FullscreenWindowService.SetClickThrough(_presentationWindow, false);
            _presentationWindow.OutputHost.Children.Remove(MediaFrame);
            _presentationWindow.OutputHost.Children.Remove(PresentationOverlay);
            _presentationWindow.OutputHost.Children.Remove(BlackoutOverlay);
            _presentationWindow.OutputClosed -= PresentationWindow_OnClosed;
            _presentationWindow.Close();
            _presentationWindow = null;
        }
        _isReturningFromPresentation = false;
        PreviewContentGrid.Children.Add(MediaFrame);
        RootLayout.Children.Add(PresentationOverlay);
        RootLayout.Children.Add(BlackoutOverlay);
        PreviewPanel.Visibility = Visibility.Visible;
        MediaFrame.Margin = new Thickness(0, 22, 0, 22);
        MediaFrame.CornerRadius = new CornerRadius(8);
        MediaFrame.BorderThickness = new Thickness(1);
        Activate();
        if (restoreAfterBlackout)
        {
            RestoreSceneAfterBlackout();
            Activate();
        }
    }

    private void PresentationWindow_OnClosed(object? sender, EventArgs e)
    {
        if (!_isReturningFromPresentation && _isPresentationMode)
            Dispatcher.BeginInvoke(new Action(ReturnToDirector));
    }

    private void SceneList_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (SceneList.SelectedItem is SceneDefinition scene) ActivateScene(scene);
    }

    private void Blackout_OnClick(object sender, RoutedEventArgs e) => ToggleBlackout();

    private void ReturnFallback_OnClick(object sender, RoutedEventArgs e) => ReturnToDirector();

    private void ToggleToolbox()
    {
        if (!_isPresentationMode) return;
        PresentationToolboxPopup.IsOpen = !PresentationToolboxPopup.IsOpen;
    }

    private void Spotlight_OnClick(object sender, RoutedEventArgs e)
        => ToggleSpotlight();

    private void ToggleSpotlight()
    {
        if (!_isPresentationMode)
        {
            StatusText.Text = "请先点击“全屏开始”，再使用聚光灯工具。";
            return;
        }
        _spotlightEnabled = !_spotlightEnabled;
        if (_spotlightEnabled)
        {
            SpotlightLayer.Visibility = Visibility.Visible;
            UpdateSpotlightVisual();
            _spotlightTimer.Start();
        }
        else
        {
            _spotlightTimer.Stop();
            SpotlightLayer.Visibility = Visibility.Collapsed;
            SpotlightDimPath.Data = null;
        }
        UpdateToolButtonLabels();
        StatusText.Text = _spotlightEnabled
            ? $"聚光灯已开启：按住鼠标左键显示 {Math.Round(_appSettings.SpotlightRadius)} 像素亮区，背景调暗 {Math.Round(_appSettings.SpotlightDimOpacity * 100)}%"
            : "聚光灯已关闭";
    }

    private void UpdateSpotlightVisual()
    {
        if (!_spotlightEnabled) return;
        var width = PresentationOverlay.ActualWidth;
        var height = PresentationOverlay.ActualHeight;
        if (width < 1 || height < 1) return;

        var bounds = new Rect(0, 0, width, height);
        SpotlightDimPath.Opacity = Math.Clamp(_appSettings.SpotlightDimOpacity, 0.15, 0.95);
        Geometry geometry = new RectangleGeometry(bounds);
        if (NativeCursor.IsLeftButtonDown && NativeCursor.TryGetPosition(out var screenPoint))
        {
            try
            {
                var local = PresentationOverlay.PointFromScreen(screenPoint);
                if (local.X >= 0 && local.Y >= 0 && local.X <= width && local.Y <= height)
                {
                    var radius = Math.Clamp(_appSettings.SpotlightRadius, 40, 800);
                    geometry = new CombinedGeometry(GeometryCombineMode.Exclude,
                        new RectangleGeometry(bounds), new EllipseGeometry(local, radius, radius));
                }
            }
            catch (InvalidOperationException)
            {
                // 展示窗口尚未连接到屏幕时忽略本次绘制。
            }
        }
        SpotlightDimPath.Data = geometry;
    }

    private void Marker_OnClick(object sender, RoutedEventArgs e)
        => ToggleMarker();

    private void ToggleMarker()
    {
        if (!_isPresentationMode)
        {
            StatusText.Text = "请先点击“全屏开始”，再使用记号笔工具。";
            return;
        }
        _markerEnabled = !_markerEnabled;
        MarkerCanvas.Visibility = _markerEnabled ? Visibility.Visible : Visibility.Collapsed;
        MarkerCanvas.IsHitTestVisible = _markerEnabled;
        MarkerCanvas.Cursor = _markerEnabled ? System.Windows.Input.Cursors.Cross : null;
        if (_markerEnabled)
        {
            _markerTimer.Start();
            PresentationOverlay.Focus();
        }
        else
        {
            FinishMarkerStroke();
            _markerTimer.Stop();
        }
        UpdatePresentationInputMode();
        UpdateToolButtonLabels();
        StatusText.Text = _markerEnabled
            ? $"记号笔已开启：左键临时标记（{Math.Round(_appSettings.MarkerTemporarySeconds, 1)} 秒后消失），右键永久标记"
            : "记号笔已关闭";
    }

    private void UpdateToolButtonLabels()
    {
        SpotlightButton.Content = _spotlightEnabled ? "关闭聚光灯" : "聚光灯";
        PresentationSpotlightButton.Content = SpotlightButton.Content;
        MarkerButton.Content = _markerEnabled ? "关闭记号笔" : "记号笔";
        PresentationMarkerButton.Content = MarkerButton.Content;
    }

    private void ClearMarker_OnClick(object sender, RoutedEventArgs e) => ClearMarkerStrokes();

    private void ClearMarkerStrokes()
    {
        if (_activeMarkerStroke is not null)
        {
            MarkerCanvas.Children.Remove(_activeMarkerStroke);
            _activeMarkerStroke = null;
            _activeMarkerButton = null;
            if (MarkerCanvas.IsMouseCaptured) MarkerCanvas.ReleaseMouseCapture();
        }
        _temporaryStrokes.Clear();
        MarkerCanvas.Children.Clear();
        if (_isPresentationMode)
            StatusText.Text = "已清除全部标记。";
    }

    private void MarkerCanvas_OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (!_markerEnabled) return;
        if (_activeMarkerStroke is not null && _activeMarkerButton == MouseButton.Right) return;
        BeginMarkerStroke(e.GetPosition(MarkerCanvas), e.RightButton == MouseButtonState.Pressed, MouseButton.Left);
        e.Handled = true;
    }

    private void MarkerCanvas_OnMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (!_markerEnabled) return;
        if (_activeMarkerStroke is not null && _activeMarkerButton == MouseButton.Left)
        {
            // 左右键同时按下：当前线条升级为永久标记。
            _activeMarkerPermanent = true;
            e.Handled = true;
            return;
        }
        BeginMarkerStroke(e.GetPosition(MarkerCanvas), true, MouseButton.Right);
        e.Handled = true;
    }

    private void MarkerCanvas_OnMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (_activeMarkerStroke is null) return;
        var point = e.GetPosition(MarkerCanvas);
        var last = _activeMarkerStroke.Points[^1];
        if (Math.Abs(point.X - last.X) < 2 && Math.Abs(point.Y - last.Y) < 2) return;
        _activeMarkerStroke.Points.Add(point);
    }

    private void MarkerCanvas_OnMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_activeMarkerButton == MouseButton.Left) FinishMarkerStroke();
    }

    private void MarkerCanvas_OnMouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_activeMarkerButton == MouseButton.Right) FinishMarkerStroke();
    }

    private void BeginMarkerStroke(System.Windows.Point point, bool permanent, MouseButton button)
    {
        FinishMarkerStroke();
        var brush = new SolidColorBrush(ParseMarkerColor());
        brush.Freeze();
        _activeMarkerStroke = new Polyline
        {
            Stroke = brush,
            StrokeThickness = Math.Clamp(_appSettings.MarkerThickness, 1, 30),
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            IsHitTestVisible = false
        };
        _activeMarkerStroke.Points.Add(point);
        _activeMarkerPermanent = permanent;
        _activeMarkerButton = button;
        MarkerCanvas.Children.Add(_activeMarkerStroke);
        MarkerCanvas.CaptureMouse();
    }

    private void FinishMarkerStroke()
    {
        if (_activeMarkerStroke is null) return;
        var stroke = _activeMarkerStroke;
        _activeMarkerStroke = null;
        _activeMarkerButton = null;
        if (MarkerCanvas.IsMouseCaptured) MarkerCanvas.ReleaseMouseCapture();
        if (_activeMarkerPermanent || _appSettings.MarkerTemporarySeconds <= 0) return;
        _temporaryStrokes.Add((stroke, DateTime.UtcNow.AddSeconds(_appSettings.MarkerTemporarySeconds)));
    }

    private void ExpireTemporaryStrokes()
    {
        if (_temporaryStrokes.Count == 0) return;
        var now = DateTime.UtcNow;
        for (var i = _temporaryStrokes.Count - 1; i >= 0; i--)
        {
            if (_temporaryStrokes[i].ExpiresAt > now) continue;
            MarkerCanvas.Children.Remove(_temporaryStrokes[i].Stroke);
            _temporaryStrokes.RemoveAt(i);
        }
    }

    private System.Windows.Media.Color ParseMarkerColor()
    {
        try
        {
            if (System.Windows.Media.ColorConverter.ConvertFromString(_appSettings.MarkerColor) is System.Windows.Media.Color color)
                return color;
        }
        catch (FormatException) { }
        catch (NotSupportedException) { }
        return System.Windows.Media.Colors.OrangeRed;
    }

    private void CaptureScreen_OnClick(object sender, RoutedEventArgs e)
        => CaptureScreen();

    private void CaptureScreen()
    {
        try
        {
            var displays = FullscreenWindowService.ListDisplays();
            var display = displays.FirstOrDefault(item => string.Equals(item.DeviceName,
                _appSettings.PresentationMonitorDeviceName, StringComparison.OrdinalIgnoreCase))
                ?? displays.FirstOrDefault(item => item.IsPrimary);
            if (display is null)
            {
                StatusText.Text = "没有检测到可截图的显示器。";
                return;
            }
            var folder = string.IsNullOrWhiteSpace(_appSettings.ScreenshotFolder)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "SceneDirector")
                : _appSettings.ScreenshotFolder;
            Directory.CreateDirectory(folder);
            var file = ScreenCaptureService.Capture(display, folder);
            StatusText.Text = $"截图已保存：{file}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            StatusText.Text = $"截图失败：{ex.Message}";
        }
    }

    private void ToggleBlackout()
    {
        if (!_isBlackout)
        {
            _isBlackout = true;
            if (_isPresentationMode)
            {
                Topmost = true;
                Activate();
            }
            StopAllInternalMedia();
            BlackoutOverlay.Visibility = Visibility.Visible;
            UpdatePresentationInputMode();
            StatusText.Text = $"黑场输出中 · {_appSettings.BlackoutShortcut} 或场景快捷键恢复";
            return;
        }

        _isBlackout = false;
        BlackoutOverlay.Visibility = Visibility.Collapsed;
        UpdatePresentationInputMode();
        RestoreSceneAfterBlackout();
    }

    private async void ActivateScene(SceneDefinition scene, bool skipTransition = false)
    {
        var wasBlackout = _isBlackout;
        var sequence = ++_activationSequence;
        var isAudioScene = IsAudioScene(scene);
        var visualSequence = isAudioScene ? _visualSequence : ++_visualSequence;
        var previousVisualScene = _activeVisualScene ?? _sceneHiddenForTransition;
        _currentScene = scene;
        _isBlackout = false;
        BlackoutOverlay.Visibility = Visibility.Collapsed;
        SceneTitle.Text = scene.Name;
        SceneMeta.Text = $"{scene.SourceKind} · {scene.Source} · {scene.Description}";
        PresentationSceneTitle.Text = scene.Name;
        StatusText.Text = $"已调度：{scene.Name} · {scene.Shortcut}";

        if (IsAudioScene(scene))
        {
            if (wasBlackout && _activeVisualScene is { } visualScene)
            {
                _sceneHiddenForTransition = null;
                ActivateScene(visualScene, skipTransition: true);
                Dispatcher.BeginInvoke(new Action(() => ActivateScene(scene, skipTransition: true)));
                return;
            }
            if (_sceneHiddenForTransition is { } pendingVisual)
            {
                _sceneHiddenForTransition = null;
                ActivateScene(pendingVisual, skipTransition: true);
                Dispatcher.BeginInvoke(new Action(() => ActivateScene(scene, skipTransition: true)));
                return;
            }
            PlayAudioScene(scene);
            ShowSceneTitle(scene, sequence);
            return;
        }

        var returningToCachedVideo = IsVideoScene(scene) && _videoPlayers.ContainsKey(scene.Id);
        var hardCut = previousVisualScene?.ContinueVideoOnSceneSwitch == true ||
                      scene.ContinueVideoOnSceneSwitch || returningToCachedVideo;
        _sceneHiddenForTransition = null;
        if (_isPresentationMode)
            SetPresentationOutputForScene(scene);
        if (previousVisualScene?.Id != scene.Id)
        {
            DeactivateVisual(previousVisualScene);
            if (_activeAudioScene is not null && !_activeAudioScene.ContinueAudioOnSceneSwitch)
                StopAudioPlayer();

            var transitionSeconds = Math.Clamp(_appSettings.SafeBackgroundTransitionSeconds, 0, 30);
            if (!skipTransition && !hardCut && transitionSeconds > 0)
            {
                UpdateBackgroundVisibility();
                _sceneHiddenForTransition = previousVisualScene;
                await Task.Delay(TimeSpan.FromSeconds(transitionSeconds));
                if (sequence != _activationSequence || _isBlackout) return;
                _sceneHiddenForTransition = null;
            }
        }
        if (sequence != _activationSequence || _isBlackout) return;

        _activeVisualScene = scene;
        SetPresentationOutputForScene(scene);
        switch (scene.SourceKind)
        {
            case SceneSourceKind.ExternalWindow:
                var activated = _externalWindows.TryActivate(scene.Source, scene.ExternalWindowProcessName,
                    _appSettings.PresentationMonitorDeviceName);
                StatusText.Text = activated
                    ? $"已激活外部窗口：{scene.Source} · {scene.Shortcut}"
                    : $"未找到外部窗口：{scene.Source} · 可重新选择窗口或使用标题关键词";
                break;
            case SceneSourceKind.LocalMedia:
                ShowVideoScene(scene);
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
                await NavigateToUrl(scene, visualSequence);
                break;
        }
        if (sequence != _activationSequence || _isBlackout) return;
        ShowSceneTitle(scene, sequence);
    }

    private void SetPresentationOutputForScene(SceneDefinition? scene)
    {
        if (!_isPresentationMode || _presentationWindow is null) return;
        var isExternalWindow = scene?.SourceKind == SceneSourceKind.ExternalWindow;
        _presentationWindow.Topmost = true;
        MediaFrame.Visibility = isExternalWindow ? Visibility.Collapsed : Visibility.Visible;
        UpdatePresentationInputMode();
    }

    private void UpdatePresentationInputMode()
    {
        if (_presentationWindow is null) return;
        var isExternalWindow = _activeVisualScene?.SourceKind == SceneSourceKind.ExternalWindow;
        FullscreenWindowService.SetClickThrough(_presentationWindow, isExternalWindow && !_markerEnabled && !_isBlackout);
    }

    private async void ShowSceneTitle(SceneDefinition scene, int sequence)
    {
        if (sequence != _activationSequence || _isBlackout) return;
        OverlayText.Text = scene.Name;
        TitleOverlay.Visibility = Visibility.Visible;
        await Task.Delay(TimeSpan.FromSeconds(5));
        if (sequence == _activationSequence && OverlayText.Text == scene.Name)
            TitleOverlay.Visibility = Visibility.Collapsed;
    }

    private static bool IsAudioScene(SceneDefinition scene) =>
        scene.SourceKind == SceneSourceKind.LocalMedia && IsAudioFile(scene.Source);

    private static bool IsAudioFile(string source) =>
        new[] { ".mp3", ".wav", ".aac", ".m4a", ".wma", ".flac" }
            .Contains(Path.GetExtension(source).ToLowerInvariant());

    private static bool IsVideoScene(SceneDefinition scene) =>
        scene.SourceKind == SceneSourceKind.LocalMedia && !IsAudioFile(scene.Source);

    private void PlayAudioScene(SceneDefinition scene)
    {
        if (_activeAudioScene?.Id == scene.Id)
        {
            if (_audioPlayer is not null) _audioPlayer.Volume = ToVlcVolume(scene.Volume);
            _activeAudioScene = scene;
            StatusText.Text = $"后台播放音频：{scene.Source}";
            return;
        }

        try
        {
            var path = Path.GetFullPath(scene.Source);
            if (!File.Exists(path))
            {
                StatusText.Text = $"找不到媒体文件：{path}";
                return;
            }

            StopAudioPlayer();
            _audioPlayer = new MediaPlayer(_libVlc)
            {
                Volume = ToVlcVolume(scene.Volume)
            };
            _audioPlayer.EncounteredError += AudioPlayer_OnEncounteredError;
            if (!_audioPlayer.Play(new Media(_libVlc, path, FromType.FromPath)))
            {
                StatusText.Text = $"音频无法开始播放：{path}";
                StopAudioPlayer();
                return;
            }
            _activeAudioScene = scene;
            StatusText.Text = $"音频播放中：{path}";
        }
        catch (Exception ex)
        {
            StatusText.Text = $"媒体文件打开失败：{ex.Message}";
        }
    }

    private void ShowVideoScene(SceneDefinition scene)
    {
        try
        {
            VideoPlayback playback;
            if (_videoPlayers.TryGetValue(scene.Id, out var cachedPlayer))
            {
                playback = cachedPlayer;
            }
            else
            {
                var path = Path.GetFullPath(scene.Source);
                if (!File.Exists(path))
                {
                    StatusText.Text = $"找不到视频文件：{path}";
                    return;
                }

                var player = new MediaPlayer(_libVlc);
                var view = new VideoView
                {
                    Visibility = Visibility.Collapsed,
                    HorizontalContentAlignment = WpfHorizontalAlignment.Stretch,
                    VerticalContentAlignment = WpfVerticalAlignment.Stretch
                };
                view.MediaPlayer = player;
                player.EncounteredError += (_, _) => Dispatcher.BeginInvoke(new Action(() =>
                    ReportMediaFailure("视频", path)));
                playback = new VideoPlayback(player, view);
                if (!player.Play(new Media(_libVlc, path, FromType.FromPath)))
                {
                    ReportMediaFailure("视频", path);
                    player.Dispose();
                    return;
                }
                _videoPlayers[scene.Id] = playback;
                VideoPlayerHost.Children.Add(view);
            }

            playback.Player.Volume = ToVlcVolume(scene.Volume);
            playback.View.Visibility = Visibility.Visible;
            if (!playback.Player.IsPlaying && !playback.Player.Play())
            {
                ReportMediaFailure("视频", scene.Source);
                return;
            }
            SafeBackgroundText.Visibility = Visibility.Collapsed;
            StatusText.Text = $"视频播放中：{scene.Source}";
        }
        catch (Exception ex)
        {
            StatusText.Text = $"视频文件打开失败：{ex.Message}";
        }
    }

    private void AudioPlayer_OnEncounteredError(object? sender, EventArgs e) =>
        Dispatcher.BeginInvoke(new Action(() => ReportMediaFailure("音频", _activeAudioScene?.Source ?? "未知文件")));

    private void ReportMediaFailure(string mediaType, string source) =>
        StatusText.Text = $"{mediaType}解码或播放失败：{source}；请检查文件编码、音频输出设备或 VLC 运行库。";

    private static int ToVlcVolume(double volume) => (int)Math.Round(Math.Clamp(volume, 0, 1) * 100);

    private void DeactivateVisual(SceneDefinition? scene)
    {
        if (scene is null) return;

        if (IsVideoScene(scene) && _videoPlayers.TryGetValue(scene.Id, out var player))
        {
            player.View.Visibility = Visibility.Collapsed;
            if (scene.ContinueVideoOnSceneSwitch)
                player.Player.Volume = scene.VideoAudioToBus ? ToVlcVolume(scene.Volume) : 0;
            else
                StopAndRemoveVideo(scene.Id, player);
        }

        ImageSurface.Visibility = Visibility.Collapsed;
        TextSurface.Visibility = Visibility.Collapsed;
        if (WebSurface.CoreWebView2 is not null) WebSurface.CoreWebView2.Stop();
        WebSurface.Visibility = Visibility.Collapsed;
        _activeVisualScene = null;
        UpdateBackgroundVisibility();
    }

    private void StopAndRemoveVideo(string sceneId, VideoPlayback playback)
    {
        try
        {
            playback.Player.Stop();
        }
        catch (Exception) { }
        playback.View.MediaPlayer = null;
        VideoPlayerHost.Children.Remove(playback.View);
        playback.Player.Dispose();
        _videoPlayers.Remove(sceneId);
    }

    private void StopAudioPlayer()
    {
        try
        {
            if (_audioPlayer is not null)
            {
                _audioPlayer.Stop();
                _audioPlayer.EncounteredError -= AudioPlayer_OnEncounteredError;
                _audioPlayer.Dispose();
            }
        }
        catch (Exception) { }
        _audioPlayer = null;
        _activeAudioScene = null;
    }

    private void StopAllInternalMedia()
    {
        ++_activationSequence;
        ++_visualSequence;
        if (_sceneHiddenForTransition is not null)
            _activeVisualScene = _sceneHiddenForTransition;
        _sceneHiddenForTransition = null;
        StopAudioPlayer();
        foreach (var entry in _videoPlayers.ToArray()) StopAndRemoveVideo(entry.Key, entry.Value);
        ImageSurface.Visibility = Visibility.Collapsed;
        TextSurface.Visibility = Visibility.Collapsed;
        WebSurface.Visibility = Visibility.Collapsed;
        if (WebSurface.CoreWebView2 is not null) WebSurface.CoreWebView2.Stop();
        UpdateBackgroundVisibility();
    }

    private void RestoreSceneAfterBlackout()
    {
        var visualScene = _activeVisualScene;
        var selectedScene = _currentScene;
        if (visualScene is not null) ActivateScene(visualScene, skipTransition: true);
        if (selectedScene is not null && IsAudioScene(selectedScene))
            ActivateScene(selectedScene, skipTransition: true);
        else if (visualScene is null && selectedScene is not null)
            ActivateScene(selectedScene, skipTransition: true);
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

    private async Task NavigateToUrl(SceneDefinition scene, int visualSequence)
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
            if (visualSequence != _visualSequence || _isBlackout) return;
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
