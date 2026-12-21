using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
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
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;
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
    private readonly AudioPlaybackService _audioPlayback;
    private AppSettings _appSettings = new();
    private SceneDefinition? _activeAudioScene;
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
    private readonly DispatcherTimer _uiTimer;
    private readonly SystemMonitorService _systemMonitor = new();
    private readonly VideoThumbnailService _thumbnailService;
    private readonly List<(Polyline Stroke, DateTime ExpiresAt)> _temporaryStrokes = [];
    private Polyline? _activeMarkerStroke;
    private MouseButton? _activeMarkerButton;
    private bool _activeMarkerPermanent;
    private SceneDefinition? _pvwScene;
    private SceneDefinition? _textOverlayScene;
    private readonly HashSet<string> _audioChainVisited = new(StringComparer.OrdinalIgnoreCase);
    private DateTime? _presentationStartedAt;
    private int _pvwThumbnailSequence;
    private int _pgmThumbnailSequence;
    private int _monitorTick;
    private bool _isRehearsalMode;
    private DateTime? _rehearsalStartedAt;
    private MediaPlayer? _pvwPreviewPlayer;
    private MediaPlayerStateCache _pvwPreviewState = new();
    private int _pvwPreviewGeneration;
    private bool _pvwPreviewAudible;
    private string? _pvwPreviewSceneId;
    private TimeSpan? _pvwPreviewDuration;
    private TimeSpan? _pvwSeekPosition;
    private TimeSpan? _pendingStartPosition;
    private string? _pendingStartSceneId;
    private bool _updatingPgmProgress;
    private bool _updatingPvwProgress;
    private bool _pgmProgressDragging;
    private bool _pvwProgressDragging;
    private readonly DispatcherTimer _mediaProgressTimer;
    private MediaPlayer? _testAudioPlayer;
    private PresentationWindow? _presentationWindow;
    private OverlayWindow? _overlayWindow;
    private bool _isReturningFromPresentation;
    private bool _editorOpen;
    private string? _pendingPvwFollowSceneId;
    private SceneDefinition? _pendingActivationScene;
    private SceneDefinition? _manualNextScene;
    private string? _manualNextSceneOwnerId;
    private TimeSpan? _pvwDuration;
    private CancellationTokenSource? _thumbnailLoadCts;
    private bool _webViewNewWindowHooked;

    private static readonly Brush LabelBrush = FrozenBrush(0x7E, 0x93, 0xA8);
    private static readonly Brush ValueBrush = FrozenBrush(0xDC, 0xE8, 0xF3);
    private static readonly Brush YellowBrush = FrozenBrush(0xFF, 0xD1, 0x66);
    private static readonly Brush CyanBrush = FrozenBrush(0x4F, 0xD1, 0xC5);
    private static readonly Brush PurpleBrush = FrozenBrush(0xC7, 0x92, 0xEA);
    private static readonly Brush OrangeBrush = FrozenBrush(0xFF, 0xA9, 0x4D);
    private static readonly Brush GreenBrush = FrozenBrush(0x3D, 0xDC, 0x97);
    private static readonly Brush RedBrush = FrozenBrush(0xFF, 0x6B, 0x6B);
    private static readonly Brush LoadNormalBrush = FrozenBrush(0x3D, 0xDC, 0x97);
    private static readonly Brush LoadWarningBrush = FrozenBrush(0xFF, 0xB0, 0x20);
    private static readonly Brush LoadCriticalBrush = FrozenBrush(0xFF, 0x45, 0x3A);
    private static readonly Brush[] SceneCardBackgrounds =
    [
        FrozenBrush(0x20, 0x3A, 0x4D),
        FrozenBrush(0x3A, 0x27, 0x47),
        FrozenBrush(0x20, 0x40, 0x38),
        FrozenBrush(0x46, 0x34, 0x20),
        FrozenBrush(0x2E, 0x2D, 0x4D),
        FrozenBrush(0x1D, 0x40, 0x45),
        FrozenBrush(0x46, 0x25, 0x35),
        FrozenBrush(0x32, 0x43, 0x22),
        FrozenBrush(0x46, 0x3D, 0x20),
        FrozenBrush(0x24, 0x37, 0x4A)
    ];
    private readonly List<SceneDefinition> _scenes =
    [
        new("ppt-a", "PPT-A", "Ctrl + Shift + F1", SceneSourceKind.ExternalWindow, "PowerPoint 窗口", "切换到已打开的 PPT-A"),
        new("ppt-b", "PPT-B", "Ctrl + Shift + F2", SceneSourceKind.ExternalWindow, "PowerPoint 窗口", "切换到已打开的 PPT-B"),
        new("music", "音乐播放", "Ctrl + Shift + F3", SceneSourceKind.LocalMedia, "music.mp3", "后台播放音频，保持当前画面"),
        new("web", "后台网页", "Ctrl + Shift + F4", SceneSourceKind.ExternalWindow, "浏览器窗口", "切换到已经打开的网页"),
        new("video", "视频片段", "Ctrl + Shift + F5", SceneSourceKind.LocalMedia, "video.mp4", "播放本地视频内容")
    ];

    private sealed class VideoPlayback
    {
        public VideoPlayback(MediaPlayer player, VideoView view)
        {
            Player = player;
            View = view;
            State.Attach(player);
        }

        public MediaPlayer Player { get; }
        public VideoView View { get; }
        public MediaPlayerStateCache State { get; } = new();
    }

    public MainWindow()
    {
        StartupTrace("ctor:begin");
        InitializeComponent();
        StartupTrace("ctor:InitializeComponent");
        WindowState = WindowState.Maximized;
        _libVlc = new LibVLC("--no-video-title-show");
        _libVlc.Log += LibVlc_OnLog;
        _audioPlayback = new AudioPlaybackService(_libVlc, () => _appSettings);
        _audioPlayback.PlaybackEnded += AudioPlayback_OnEnded;
        _audioPlayback.PlaybackFailed += AudioPlayback_OnFailed;
        _audioPlayback.SnapshotChanged += AudioPlayback_OnSnapshotChanged;
        StartupTrace("ctor:main LibVLC");
        _spotlightTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
        _spotlightTimer.Tick += (_, _) => UpdateSpotlightVisual();
        _markerTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        _markerTimer.Tick += (_, _) => ExpireTemporaryStrokes();
        _thumbnailService = new VideoThumbnailService();
        StartupTrace("ctor:thumbnail service");
        _uiTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _uiTimer.Tick += (_, _) => UpdateDashboard();
        _mediaProgressTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _mediaProgressTimer.Tick += (_, _) => UpdateMediaProgress();
        var savedScenes = _sceneStore.LoadOrCreate(_scenes);
        _scenes.Clear();
        _scenes.AddRange(savedScenes);
        _appSettings = _sceneStore.LoadSettings();
        StartupTrace("ctor:settings");
        UpdateAudioOutputLabel();
        LoadSafeBackground();
        UpdateShortcutTooltips();
        AssignSceneCardBackgrounds();
        SceneList.ItemsSource = _scenes;
        SceneCountText.Text = $"{_scenes.Count} 条节目";
        SceneEmptyHint.Visibility = _scenes.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        RefreshSceneAvailability();
        _hotkeys = new GlobalHotkeyService(this);
        if (_scenes.Count > 0) SceneList.SelectedIndex = 0;
        // 批量缩略图放到窗口 Loaded 之后启动，确保主界面先显示；
        // 缩略图解码本身也由 VideoThumbnailService 在线程池执行。
        Loaded += (_, _) =>
        {
            StartupTrace("window:Loaded");
            _mediaProgressTimer.Start();
            _ = LoadSceneThumbnailsAsync();
        };
        RegisterHotkeys();
        _systemMonitor.Refresh();
        _uiTimer.Start();
        UpdateDashboard();
        UpdatePgmPanel();
        StartupTrace("ctor:ready");
        Closed += (_, _) =>
        {
            _isReturningFromPresentation = true;
            _presentationWindow?.Close();
            _overlayWindow?.Close();
            StopAllInternalMedia();
            StopPvwPreview();
            _testAudioPlayer?.Dispose();
            _audioPlayback.Dispose();
            _mediaProgressTimer.Stop();
            _libVlc.Log -= LibVlc_OnLog;
            _thumbnailService.Dispose();
            _hotkeys.Dispose();
            _libVlc.Dispose();
        };
    }

    private static void StartupTrace(string stage)
    {
        try
        {
            var folder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "SceneDirector");
            Directory.CreateDirectory(folder);
            File.AppendAllText(Path.Combine(folder, "startup.log"),
                $"{DateTimeOffset.Now:O} {stage}{Environment.NewLine}");
        }
        catch (Exception)
        {
            // 启动日志不能影响应用启动。
        }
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
        bindings.Add((_appSettings.PushPreviewShortcut, () => Dispatcher.BeginInvoke(new Action(PushPreviewToPgm))));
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
        IReadOnlyList<AudioOutputOption> audioOptions;
        try
        {
            audioOptions = AudioOutputCatalog.Build(_libVlc);
        }
        catch (Exception ex)
        {
            MediaLogService.Write($"音频输出选项加载失败：{ex.GetType().Name}: {ex.Message}");
            audioOptions = new List<AudioOutputOption>
            {
                new("auto", string.Empty, "系统默认（自动选择）")
            };
        }

        var dialog = new AppSettingsWindow(_appSettings, _scenes.Select(scene => scene.Shortcut).ToList(),
            audioOptions, TestAudioOutput) { Owner = this };
        if (dialog.ShowDialog() != true || dialog.Result is not AppSettings settings) return;
        var previousSettings = _appSettings;
        _appSettings = settings;
        UpdateAudioOutputLabel();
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
            UpdateAudioOutputLabel();
            UpdateShortcutTooltips();
            RegisterHotkeys();
            return;
        }
        ApplyAudioSettingsToExistingPlayers();
        SaveConfiguration();
        StatusText.Text = $"设置已保存 · 音频输出：{AudioOutputCatalog.Describe(_appSettings)}（下一次媒体播放生效）";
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

    private void UpdateAudioOutputLabel()
    {
        AudioOutputText.Text = $"音频：{AudioOutputCatalog.Describe(_appSettings)}";
    }

    private void LibVlc_OnLog(object? sender, LogEventArgs e)
    {
        if (e.Level is not (LogLevel.Warning or LogLevel.Error)) return;
        MediaLogService.Write($"LibVLC {e.Level} [{e.Module}] {e.Message}");
    }

    private void ApplyAudioSettingsToExistingPlayers()
    {
        _audioPlayback.ApplySettings(_appSettings);
        MediaLogService.Write("音频输出变更：不热切换任何正在播放的媒体；下一次素材绑定生效");
    }

    private void TestAudioOutput(AudioOutputOption option)
    {
        try
        {
            var path = EnsureTestToneFile();
            if (_testAudioPlayer is { } previousTest)
                _ = MediaPlayerRelease.Release(previousTest, "旧测试音");
            var player = new MediaPlayer(_libVlc) { Volume = 80 };
            var testSettings = new AppSettings
            {
                AudioOutputModule = option.Module,
                AudioOutputDevice = option.DeviceId,
                AudioOutputDeviceName = option.DisplayName
            };
            using var media = new Media(_libVlc, path, FromType.FromPath);
            AudioOutputCatalog.ConfigureMedia(media, testSettings, $"测试音 · {option.DisplayName}");
            player.EncounteredError += (_, _) =>
                MediaLogService.Write($"测试音播放失败：{option.DisplayName}");
            _testAudioPlayer = player;
            if (!player.Play(media))
            {
                MediaLogService.Write($"测试音无法开始：{option.DisplayName}");
                StatusText.Text = $"测试音无法开始：{option.DisplayName}";
                return;
            }
            StatusText.Text = $"正在测试音频输出：{option.DisplayName}（应听到约 1 秒提示音）";
            MediaLogService.Write($"测试音开始：{option.DisplayName}");
        }
        catch (Exception ex)
        {
            MediaLogService.Write($"测试音异常：{option.DisplayName} {ex.GetType().Name}: {ex.Message}");
            StatusText.Text = $"测试音失败：{ex.Message}";
        }
    }

    private static string EnsureTestToneFile()
    {
        var path = Path.Combine(Path.GetTempPath(), "SceneDirector-test-tone.wav");
        if (File.Exists(path) && new FileInfo(path).Length > 44) return path;

        const int sampleRate = 44100;
        const double seconds = 1.2;
        var sampleCount = (int)(sampleRate * seconds);
        using var stream = File.Create(path);
        using var writer = new BinaryWriter(stream);
        writer.Write("RIFF"u8.ToArray());
        writer.Write(36 + sampleCount * 2);
        writer.Write("WAVE"u8.ToArray());
        writer.Write("fmt "u8.ToArray());
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(sampleRate);
        writer.Write(sampleRate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("data"u8.ToArray());
        writer.Write(sampleCount * 2);
        for (var i = 0; i < sampleCount; i++)
        {
            var frequency = i < sampleCount / 2 ? 660.0 : 880.0;
            var fade = Math.Min(1.0, Math.Min(i, sampleCount - i) / (sampleRate * 0.02));
            var value = (short)(Math.Sin(2 * Math.PI * frequency * i / sampleRate) * short.MaxValue * 0.35 * fade);
            writer.Write(value);
        }
        return path;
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

    private void ClearAll_OnClick(object sender, RoutedEventArgs e)
    {
        if (_isPresentationMode || _isRehearsalMode)
        {
            StatusText.Text = "演播或彩排进行中，无法清除所有节目。请先结束演播/彩排。";
            return;
        }
        if (MessageBox.Show(this,
                "将清空所有节目与快捷键，并新建一套空白演播方案。\n\n全局设置（保底图、演示设置、显示器选择等）会保留。\n清除前会自动备份当前方案。\n\n是否继续？",
                "清除所有", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;

        try
        {
            var backupFolder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "SceneDirector", "backups");
            Directory.CreateDirectory(backupFolder);
            var backupPath = Path.Combine(backupFolder, $"profile-{DateTime.Now:yyyyMMdd-HHmmss}.sdp");
            _sceneStore.ExportProfile(backupPath, $"自动备份 {DateTime.Now:yyyy-MM-dd HH:mm:ss}", _scenes, _appSettings);

            _thumbnailLoadCts?.Cancel();
            _thumbnailService.CancelPendingCaptures();
            StopAllInternalMedia();
            HideTextOverlay();
            _isBlackout = false;
            BlackoutOverlay.Visibility = Visibility.Collapsed;
            PgmBlackoutOverlay.Visibility = Visibility.Collapsed;
            RehearsalPlaceholder.Visibility = Visibility.Collapsed;
            TitleOverlay.Visibility = Visibility.Collapsed;
            PresentationTitleOverlay.Visibility = Visibility.Collapsed;
            _scenes.Clear();
            _pvwScene = null;
            _currentScene = null;
            _manualNextScene = null;
            _manualNextSceneOwnerId = null;
            _activeVisualScene = null;
            _activeAudioScene = null;
            _sceneHiddenForTransition = null;
            _pendingActivationScene = null;
            _pendingPvwFollowSceneId = null;
            _pendingStartSceneId = null;
            _pendingStartPosition = null;
            _pvwDuration = null;
            RefreshSceneList(-1);
            RegisterHotkeys();
            SaveConfiguration();
            UpdatePgmPanel();
            StatusText.Text = $"已清除所有节目，全局设置保留。备份文件：{backupPath}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or ArgumentException or NotSupportedException)
        {
            MessageBox.Show(this, $"清除所有失败：{ex.Message}", "清除失败", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void PvwEdit_OnClick(object sender, RoutedEventArgs e)
    {
        if (_pvwScene is null)
        {
            StatusText.Text = "PVW 为空：请先点击左侧节目条。";
            return;
        }
        EditScene(_pvwScene);
    }

    private void PvwPreview_OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount != 2) return;
        e.Handled = true;
        PvwEdit_OnClick(sender, e);
    }

    private void SetAsNext_OnClick(object sender, RoutedEventArgs e)
    {
        var current = CurrentProgramScene() ??
                      (_currentScene is { } fallback && _scenes.Contains(fallback) ? fallback : null);
        if (current is null)
        {
            StatusText.Text = "当前没有正在播放的节目，无法设定下一节目。";
            return;
        }
        if (_pvwScene is null)
        {
            StatusText.Text = "PVW 为空：请先点击左侧节目条。";
            return;
        }
        if (_pvwScene.Id == current.Id)
        {
            StatusText.Text = "不能把当前节目本身设为下一节目。";
            return;
        }
        if (current.SourceKind is SceneSourceKind.ExternalWindow or SceneSourceKind.Application)
        {
            StatusText.Text = "当前 PGM 为应用窗口/外部窗口节目，不适用“下一节目”设定。";
            return;
        }
        if (current.IsAudioScene != _pvwScene.IsAudioScene)
        {
            StatusText.Text = "下一节目必须与当前节目同为音频或同为视觉节目，避免播放链冲突。";
            return;
        }

        var existing = ResolveNextScene(current);
        if (existing is not null)
        {
            var overwrite = MessageBox.Show(this,
                $"当前播放节目已有设定下一节目，【{existing.Name}】，是否强制覆盖？",
                "覆盖下一节目", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (overwrite != MessageBoxResult.Yes) return;
        }

        _manualNextScene = _pvwScene;
        _manualNextSceneOwnerId = current.Id;
        UpdatePgmPanel();
        MediaLogService.Write($"设定下一节目：owner={current.Id} next={_pvwScene.Id} " +
                              $"activeVisual={_activeVisualScene?.Id ?? "null"} activeAudio={_activeAudioScene?.Id ?? "null"}");
        StatusText.Text = $"已设定下一节目：{current.Name} → {_pvwScene.Name}（不会立即推入）";
    }

    private void PgmPause_OnClick(object sender, RoutedEventArgs e)
    {
        if (_activeAudioScene is not null && (_audioPlayback.HasPlayer || _audioPlayback.IsLoading))
        {
            PgmAudioPause_OnClick(sender, e);
            return;
        }
        if (_activeVisualScene is { IsVideoScene: true } video && _videoPlayers.TryGetValue(video.Id, out var playback))
        {
            ToggleVideoPlayback(playback, video.Name);
            UpdateMediaButtonLabels();
            return;
        }
        StatusText.Text = "PGM 当前没有可暂停的媒体。";
    }

    private void PgmStop_OnClick(object sender, RoutedEventArgs e)
    {
        if (_activeAudioScene is not null)
        {
            PgmAudioStop_OnClick(sender, e);
            return;
        }
        if (_activeVisualScene is { IsVideoScene: true } video && _videoPlayers.TryGetValue(video.Id, out var playback))
        {
            StopAndRemoveVideo(video.Id, playback);
            ClearManualNextFor(video);
            _activeVisualScene = null;
            ShowSafeBackground();
            UpdatePgmPanel();
            StatusText.Text = $"视频已停止：{video.Name}";
            UpdateMediaButtonLabels();
            return;
        }
        StatusText.Text = "PGM 当前没有可停止的媒体。";
    }

    private void PgmRewind_OnClick(object sender, RoutedEventArgs e)
    {
        if (_activeAudioScene is not null && (_audioPlayback.HasPlayer || _audioPlayback.IsLoading))
        {
            PgmAudioRewind_OnClick(sender, e);
            return;
        }
        if (_activeVisualScene is { IsVideoScene: true } video && _videoPlayers.TryGetValue(video.Id, out var playback))
        {
            SeekVideo(playback, TimeSpan.Zero);
            StatusText.Text = $"视频已回到初始帧：{video.Name}";
            UpdateMediaButtonLabels();
            return;
        }
        StatusText.Text = "PGM 当前没有可回起点的媒体。";
    }

    private void PgmProgress_OnDragStart(object sender, MouseButtonEventArgs e) => _pgmProgressDragging = true;

    private void PgmProgress_OnDragEnd(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_pgmProgressDragging) return;
        _pgmProgressDragging = false;
        SeekPgmToSlider();
    }

    private void PvwProgress_OnDragStart(object sender, MouseButtonEventArgs e) => _pvwProgressDragging = true;

    private void PvwProgress_OnDragEnd(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_pvwProgressDragging) return;
        _pvwProgressDragging = false;
        SeekPvwToSlider();
    }

    private void PgmProgress_OnValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_updatingPgmProgress) return;
        var position = TimeSpan.FromSeconds(Math.Max(0, e.NewValue));
        if (_pgmProgressDragging)
        {
            PgmProgressTime.Text = $"{FormatClock(position)} / {FormatClock(GetActivePgmDuration())}";
            return;
        }
        SeekPgm(position);
    }

    private void SeekPgmToSlider() => SeekPgm(TimeSpan.FromSeconds(Math.Max(0, PgmProgressSlider.Value)));

    private void SeekPgm(TimeSpan position)
    {
        if (_activeAudioScene is not null && (_audioPlayback.HasPlayer || _audioPlayback.IsLoading))
        {
            _audioPlayback.Seek(position);
            UpdatePgmProgressDisplay(position, GetActivePgmDuration());
            StatusText.Text = $"PGM 已定位到 {FormatClock(position)}。";
            return;
        }
        if (_activeVisualScene is { IsVideoScene: true } video &&
            _videoPlayers.TryGetValue(video.Id, out var playback))
        {
            SeekVideo(playback, position);
            UpdatePgmProgressDisplay(position, GetActivePgmDuration());
            StatusText.Text = $"PGM 已定位到 {FormatClock(position)}。";
        }
    }

    private void SeekPvwToSlider() =>
        SeekPvwPreview(TimeSpan.FromSeconds(Math.Max(0, PvwProgressSlider.Value)));

    private static void SeekVideo(VideoPlayback playback, TimeSpan position)
    {
        var player = playback.Player;
        var target = Math.Max(0, (long)position.TotalMilliseconds);
        _ = Task.Run(() =>
        {
            try
            {
                if (playback.State.State is VLCState.Playing or VLCState.Paused)
                    player.Time = target;
                else
                {
                    player.Play();
                    player.Pause();
                    player.Time = target;
                }
            }
            catch (Exception ex)
            {
                MediaLogService.Write($"视频定位失败：{ex.GetType().Name}: {ex.Message}");
            }
        });
    }

    private static void ToggleVideoPlayback(VideoPlayback playback, string name)
    {
        var willPlay = !playback.State.IsPlaying;
        _ = Task.Run(() =>
        {
            try
            {
                if (willPlay) playback.Player.Play();
                else playback.Player.Pause();
            }
            catch (Exception ex)
            {
                MediaLogService.Write($"视频暂停/继续失败：{ex.GetType().Name}: {ex.Message}");
            }
        });
    }

    private TimeSpan GetActivePgmDuration()
    {
        if (_activeAudioScene is not null && _audioPlayback.HasPlayer)
            return TimeSpan.FromMilliseconds(Math.Max(0, _audioPlayback.Snapshot.LengthMs));
        if (_activeVisualScene is { IsVideoScene: true } video &&
            _videoPlayers.TryGetValue(video.Id, out var playback))
            return TimeSpan.FromMilliseconds(Math.Max(0, playback.State.LengthMs));
        return TimeSpan.Zero;
    }

    private void UpdatePgmProgressDisplay(TimeSpan time, TimeSpan duration)
    {
        if (duration < time) duration = time;
        _updatingPgmProgress = true;
        PgmProgressSlider.Maximum = Math.Max(1, duration.TotalSeconds);
        PgmProgressSlider.Value = Math.Clamp(time.TotalSeconds, 0, PgmProgressSlider.Maximum);
        PgmProgressTime.Text = $"{FormatClock(time)} / {(duration > TimeSpan.Zero ? FormatClock(duration) : "00:00:00")}";
        _updatingPgmProgress = false;
    }

    private void UpdateMediaProgress()
    {
        if (!_pgmProgressDragging && !PgmProgressSlider.IsMouseCaptureWithin)
        {
            var hasPgmMedia = _activeAudioScene is not null || _activeVisualScene is { IsVideoScene: true };
            if (hasPgmMedia)
            {
                TimeSpan time;
                TimeSpan duration;
                if (_activeAudioScene is not null && _audioPlayback.HasPlayer)
                {
                    var snapshot = _audioPlayback.Snapshot;
                    time = TimeSpan.FromMilliseconds(Math.Max(0, snapshot.TimeMs));
                    duration = TimeSpan.FromMilliseconds(Math.Max(0, snapshot.LengthMs));
                }
                else if (_activeVisualScene is { IsVideoScene: true } video &&
                         _videoPlayers.TryGetValue(video.Id, out var playback))
                {
                    time = TimeSpan.FromMilliseconds(Math.Max(0, playback.State.TimeMs));
                    duration = TimeSpan.FromMilliseconds(Math.Max(0, playback.State.LengthMs));
                }
                else
                {
                    time = TimeSpan.Zero;
                    duration = TimeSpan.Zero;
                }
                UpdatePgmProgressDisplay(time, duration);
            }
            else
            {
                UpdatePgmProgressDisplay(TimeSpan.Zero, TimeSpan.Zero);
            }
        }

        if (_pvwPreviewPlayer is not null && !_pvwProgressDragging && !PvwProgressSlider.IsMouseCaptureWithin)
        {
            var time = TimeSpan.FromMilliseconds(Math.Max(0, _pvwPreviewState.TimeMs));
            var duration = _pvwPreviewState.LengthMs > 0
                ? TimeSpan.FromMilliseconds(_pvwPreviewState.LengthMs)
                : _pvwPreviewDuration ?? _pvwDuration ?? TimeSpan.Zero;
            _pvwPreviewDuration = duration > TimeSpan.Zero ? duration : _pvwPreviewDuration;
            _pvwSeekPosition = time;
            UpdatePvwProgressDisplay(time, duration);
        }
        else if (_pvwScene is { IsMediaScene: true } && IsSceneOnAir(_pvwScene) &&
                 !_pvwProgressDragging && !PvwProgressSlider.IsMouseCaptureWithin)
        {
            TimeSpan time;
            TimeSpan duration;
            if (_activeAudioScene?.Id == _pvwScene.Id && _audioPlayback.HasPlayer)
            {
                var snapshot = _audioPlayback.Snapshot;
                time = TimeSpan.FromMilliseconds(Math.Max(0, snapshot.TimeMs));
                duration = TimeSpan.FromMilliseconds(Math.Max(0, snapshot.LengthMs));
            }
            else if (_videoPlayers.TryGetValue(_pvwScene.Id, out var playback))
            {
                time = TimeSpan.FromMilliseconds(Math.Max(0, playback.State.TimeMs));
                duration = TimeSpan.FromMilliseconds(Math.Max(0, playback.State.LengthMs));
            }
            else
            {
                time = TimeSpan.Zero;
                duration = _pvwDuration ?? TimeSpan.Zero;
            }
            _pvwSeekPosition = time;
            UpdatePvwProgressDisplay(time, duration);
        }

        UpdateMediaButtonLabels();
    }

    private void UpdateMediaButtonLabels()
    {
        var pgmPlaying = _activeAudioScene is not null && _audioPlayback.IsPlaying ||
                         _activeVisualScene is { IsVideoScene: true } video &&
                         _videoPlayers.TryGetValue(video.Id, out var pgmPlayback) && pgmPlayback.State.IsPlaying;
        PgmPauseButton.Content = pgmPlaying ? "⏸" : "▶";

        var pvwPlaying = _pvwPreviewPlayer is not null && _pvwPreviewState.IsPlaying ||
                         _pvwScene is not null && _activeAudioScene?.Id == _pvwScene.Id && _audioPlayback.IsPlaying ||
                         _pvwScene is not null && _videoPlayers.TryGetValue(_pvwScene.Id, out var pvwPlayback) &&
                         pvwPlayback.State.IsPlaying;
        PvwPauseButton.Content = pvwPlaying ? "⏸" : "▶";
    }

    private void PgmFrameBack_OnClick(object sender, RoutedEventArgs e) =>
        StepVideoFrame(_activeVisualScene, -1);

    private void PgmFrameForward_OnClick(object sender, RoutedEventArgs e) =>
        StepVideoFrame(_activeVisualScene, 1);

    private void PvwFrameBack_OnClick(object sender, RoutedEventArgs e) =>
        StepPvwFrame(-1);

    private void PvwFrameForward_OnClick(object sender, RoutedEventArgs e) =>
        StepPvwFrame(1);

    private void StepVideoFrame(SceneDefinition? scene, int direction)
    {
        if (scene is null || !scene.IsVideoScene || !_videoPlayers.TryGetValue(scene.Id, out var playback))
        {
            StatusText.Text = "逐帧控制仅适用于已经开始播放的视频节目。";
            return;
        }

        var player = playback.Player;
        var wasPlaying = playback.State.IsPlaying;
        var name = scene.Name;
        _ = Task.Run(() =>
        {
            try
            {
                if (wasPlaying) player.Pause();
                if (direction > 0)
                {
                    player.NextFrame();
                }
                else
                {
                    var fps = player.Fps > 0 ? player.Fps : 25;
                    var step = (long)Math.Max(1, Math.Round(1000.0 / fps));
                    player.Time = Math.Max(0, player.Time - step);
                }
                Dispatcher.BeginInvoke(new Action(() => StatusText.Text = direction > 0
                    ? $"视频前进一帧：{name}"
                    : $"视频后退一帧：{name}"));
            }
            catch (Exception ex)
            {
                Dispatcher.BeginInvoke(new Action(() => StatusText.Text = $"逐帧操作失败：{ex.Message}"));
            }
        });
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
        PvwPushArrowButton.ToolTip = $"将当前 PVW 推入 PGM：{_appSettings.PushPreviewShortcut}";
        PvwPushHint.Text = $"{_appSettings.PushPreviewShortcut} / 左侧箭头推入";
        PvwSetNextArrowButton.ToolTip = "将当前 PVW 设为当前 PGM 节目的下一节目；不会立即推入";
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
        var scene = SceneList.SelectedItem as SceneDefinition ?? _pvwScene;
        if (scene is null)
        {
            MessageBox.Show(this, "请先从左侧选择一个快捷键。", "快捷键设置", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        EditScene(scene);
    }

    private void CreateShortcut_OnClick(object sender, RoutedEventArgs e) => EditScene(null);

    private void EditSceneFromContextMenu_OnClick(object sender, RoutedEventArgs e)
    {
        var menuItem = sender as MenuItem;
        var contextMenu = menuItem?.Parent as ContextMenu;
        var target = contextMenu?.PlacementTarget as FrameworkElement;
        var scene = target?.DataContext as SceneDefinition
                    ?? target?.Tag as SceneDefinition
                    ?? menuItem?.DataContext as SceneDefinition;
        if (scene is null)
        {
            StatusText.Text = "无法确定要编辑的节目，请重新右键节目卡片后重试。";
            return;
        }
        EditScene(scene);
    }

    private void SceneList_OnPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e) =>
        SelectSceneFromPointer(e);

    private void SceneList_OnPreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
        => SelectSceneFromPointer(e);

    private void SelectSceneFromPointer(MouseButtonEventArgs e)
    {
        if (e.OriginalSource is not DependencyObject source) return;
        if (ItemsControl.ContainerFromElement(SceneList, source) is not ListBoxItem item) return;
        if (item.DataContext is SceneDefinition scene) SelectPvwScene(scene);
    }

    private void EditScene(SceneDefinition? scene)
    {
        if (scene is not null && IsSceneOnAir(scene))
        {
            MessageBox.Show(this,
                "当前节目正在正式输出，编辑会中断演出。请先停止该节目或切换到其他节目后再编辑。",
                "节目正在播出", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var editor = new SceneEditorWindow(scene, _scenes) { Owner = this };
        _editorOpen = true;
        try
        {
            if (editor.ShowDialog() != true) return;

            if (editor.DeleteRequested && editor.OriginalSceneId is { } deleteId)
            {
                var deleteIndex = _scenes.FindIndex(item => item.Id == deleteId);
                if (deleteIndex < 0) return;
                var target = _scenes[deleteIndex];
                if (IsSceneOnAir(target))
                {
                    MessageBox.Show(this,
                        "该节目在编辑期间已被推入 PGM 或正在转场，不能删除。请先停止或切换节目后再试。",
                        "节目正在播出", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                ReleaseSceneRuntime(target);
                if (_manualNextScene?.Id == deleteId)
                {
                    _manualNextScene = null;
                    _manualNextSceneOwnerId = null;
                }
                _scenes.RemoveAt(deleteIndex);
                ClearDanglingNextScenes(deleteId);
                RefreshSceneList(Math.Min(deleteIndex, _scenes.Count - 1));
                RegisterHotkeys();
                SaveConfiguration();
                StatusText.Text = "已删除快捷键及对应场景，并清理指向它的下一场景引用。";
                return;
            }

            if (editor.Result is not SceneDefinition updated) return;
            if (!ValidateNextScene(updated)) return;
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
                if (IsSceneOnAir(previous))
                {
                    MessageBox.Show(this,
                        "该节目在编辑期间已被推入 PGM 或正在转场，保存会中断演出，因此本次修改未保存。请先停止或切换节目后再试。",
                        "节目正在播出", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                var sameSource = previous.SourceKind == updated.SourceKind &&
                                 string.Equals(previous.Source, updated.Source, StringComparison.OrdinalIgnoreCase);
                if (!sameSource)
                    ReleaseSceneRuntime(previous);
                if (sameSource)
                    updated.Thumbnail = previous.Thumbnail;
                _scenes[existingIndex] = updated;
                if (!sameSource) _ = LoadSceneThumbnailAsync(updated);
            }
            else
            {
                _scenes.Add(updated);
                existingIndex = _scenes.Count - 1;
                _ = LoadSceneThumbnailAsync(updated);
            }

            RefreshSceneList(existingIndex);
            RegisterHotkeys();
            SaveConfiguration();
            if (_pvwScene?.Id == updated.Id) PreviewScene(updated);
            StatusText.Text = editor.OriginalSceneId is null
                ? $"已创建快捷键：{updated.Shortcut} · {updated.Name}"
                : $"快捷键场景已更新：{updated.Shortcut} · {updated.Name}";
        }
        finally
        {
            _editorOpen = false;
            ApplyPendingPvwFollow();
        }
    }

    private void ClearDanglingNextScenes(string deletedId)
    {
        for (var i = 0; i < _scenes.Count; i++)
        {
            if (!string.Equals(_scenes[i].NextSceneId, deletedId, StringComparison.OrdinalIgnoreCase)) continue;
            _scenes[i] = _scenes[i] with { NextSceneId = string.Empty, AutoAdvance = false };
        }
    }

    private void RefreshSceneList(int selectedIndex)
    {
        RefreshSceneAvailability();
        AssignSceneCardBackgrounds();
        SceneList.ItemsSource = null;
        SceneList.ItemsSource = _scenes;
        SceneCountText.Text = $"{_scenes.Count} 条节目";
        SceneEmptyHint.Visibility = _scenes.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_scenes.Count == 0)
        {
            ++_pvwThumbnailSequence;
            PvwPreviewAspect.AspectRatio = 16d / 9d;
            _pvwScene = null;
            _pvwDuration = null;
            PvwSceneTitle.Text = "尚未选择节目";
            PvwSceneMeta.Text = string.Empty;
            PvwSceneInfo.Text = string.Empty;
            PvwTitleText.Text = string.Empty;
            PvwThumbnail.Source = null;
            PvwThumbnail.Visibility = Visibility.Collapsed;
            PvwTextPreview.Visibility = Visibility.Collapsed;
            PvwPlaceholderText.Text = "点击左侧节目条预监";
            PvwPlaceholderText.Visibility = Visibility.Visible;
            return;
        }
        SceneList.SelectedIndex = Math.Clamp(selectedIndex, 0, _scenes.Count - 1);
    }

    private void AssignSceneCardBackgrounds()
    {
        for (var i = 0; i < _scenes.Count; i++)
            _scenes[i].CardBackground = SceneCardBackgrounds[i % SceneCardBackgrounds.Length];
    }

    private void RefreshSceneAvailability()
    {
        IReadOnlyList<VisibleWindowInfo>? visibleWindows = null;
        if (_scenes.Any(scene => scene.SourceKind is SceneSourceKind.ExternalWindow or SceneSourceKind.Application))
        {
            try { visibleWindows = _externalWindows.ListVisibleWindows(); }
            catch (Exception ex) { MediaLogService.Write($"窗口列表枚举失败：{ex.GetType().Name}: {ex.Message}"); }
        }
        foreach (var scene in _scenes)
        {
            var availability = SceneAvailabilityService.Evaluate(scene, _externalWindows, visibleWindows);
            scene.IsMissing = availability.IsMissing;
            scene.MissingReason = availability.Reason;
        }
    }

    private void RefreshSceneAvailability_OnClick(object sender, RoutedEventArgs e)
    {
        RefreshSceneAvailability();
        StatusText.Text = _scenes.Any(scene => scene.IsMissing)
            ? $"检测完成：{_scenes.Count(scene => scene.IsMissing)} 个节目标记为 MISSING。"
            : "检测完成：所有节目均可访问。";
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
        (settings.CaptureScreenShortcut, "截屏"),
        (settings.PushPreviewShortcut, "PVW 推入 PGM")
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

    private void Rehearsal_OnClick(object sender, RoutedEventArgs e)
    {
        if (_isRehearsalMode)
        {
            StopRehearsal();
            return;
        }
        if (_isPresentationMode)
        {
            StatusText.Text = "演播进行中，无法进入本机彩排。请先结束演播。";
            return;
        }
        StartRehearsal();
    }

    private void StartRehearsal()
    {
        _isBlackout = false;
        BlackoutOverlay.Visibility = Visibility.Collapsed;
        _isRehearsalMode = true;
        _rehearsalStartedAt = DateTime.Now;
        RehearsalBadge.Visibility = Visibility.Visible;
        RehearsalButton.Content = "结束彩排";
        StartPresentationButton.IsEnabled = false;
        ClearAllButton.IsEnabled = false;
        PgmBlackoutOverlay.Visibility = Visibility.Collapsed;
        UpdateDashboard();
        UpdatePgmPanel();
        StatusText.Text = "本机彩排中：所有媒体只在 PGM 窗口输出，不占用扩展屏；再次点击“结束彩排”退出。";
    }

    private void StopRehearsal()
    {
        if (!_isRehearsalMode) return;
        _isRehearsalMode = false;
        _rehearsalStartedAt = null;
        RehearsalBadge.Visibility = Visibility.Collapsed;
        RehearsalButton.Content = "本机彩排";
        StartPresentationButton.IsEnabled = true;
        ClearAllButton.IsEnabled = true;
        RehearsalPlaceholder.Visibility = Visibility.Collapsed;
        StopPvwPreview();
        StopAllInternalMedia();
        ClearRuntimeProgramState();
        _isBlackout = false;
        BlackoutOverlay.Visibility = Visibility.Collapsed;
        PgmBlackoutOverlay.Visibility = Visibility.Collapsed;
        ShowSafeBackground();
        UpdateDashboard();
        UpdatePgmPanel();
        StatusText.Text = "已结束本机彩排，媒体已全部停止。";
    }

    private void StartPresentation_OnClick(object sender, RoutedEventArgs e)
    {
        if (_isPresentationMode)
        {
            if (MessageBox.Show(this, "确定结束演播并返回导播台吗？\n\n通过快捷键返回时不会出现此确认。",
                    "结束演播", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;
            ReturnToDirector();
            return;
        }
        if (_isRehearsalMode)
        {
            StatusText.Text = "正在本机彩排，请先点击“结束彩排”，再开始正式演播。";
            return;
        }
        _isPresentationMode = true;
        _presentationStartedAt = DateTime.Now;
        StartPresentationButton.Content = "演播结束！";
        ClearAllButton.IsEnabled = false;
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
        RehearsalPlaceholder.Visibility = Visibility.Collapsed;

        _presentationWindow = new PresentationWindow { Owner = this, Topmost = true };
        _presentationWindow.OutputClosed += PresentationWindow_OnClosed;
        _overlayWindow = new OverlayWindow { Owner = this, Topmost = true };
        PreviewContentGrid.Children.Remove(MediaFrame);
        RootLayout.Children.Remove(PresentationOverlay);
        RootLayout.Children.Remove(BlackoutOverlay);
        _presentationWindow.OutputHost.Children.Add(MediaFrame);
        _overlayWindow.OverlayHost.Children.Add(PresentationOverlay);
        _overlayWindow.OverlayHost.Children.Add(BlackoutOverlay);
        MediaFrame.Margin = new Thickness(0);
        MediaFrame.CornerRadius = new CornerRadius(0);
        MediaFrame.BorderThickness = new Thickness(0);
        PresentationOverlay.Visibility = Visibility.Visible;
        BlackoutOverlay.Visibility = Visibility.Collapsed;
        _presentationWindow.Show();
        _overlayWindow.Show();
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (_presentationWindow is null || _overlayWindow is null) return;
            FullscreenWindowService.CoverMonitor(_presentationWindow, _appSettings.PresentationMonitorDeviceName);
            FullscreenWindowService.CoverMonitor(_overlayWindow, _appSettings.PresentationMonitorDeviceName);
            FullscreenWindowService.SetClickThrough(_overlayWindow, true);
            SetPresentationOutputForScene(_activeVisualScene);
            FullscreenWindowService.BringToTop(_overlayWindow);
            PresentationOverlay.Focus();
        }));
        UpdatePgmPanel();
        StatusText.Text = $"扩展屏展示中 · 主屏保留导播台 · {_appSettings.PushPreviewShortcut} 推入 PVW · 按 {_appSettings.ReturnToDirectorShortcut} 返回普通模式";
    }

    private void ReturnToDirector()
    {
        if (_isRehearsalMode)
        {
            StopRehearsal();
            return;
        }
        if (!_isPresentationMode) return;
        var restoreAfterBlackout = _isBlackout;
        _isBlackout = false;
        _isPresentationMode = false;
        _presentationStartedAt = null;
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
        StopPvwPreview();
        StopAllInternalMedia();
        ClearRuntimeProgramState();

        _isReturningFromPresentation = true;
        if (_presentationWindow is not null)
        {
            FullscreenWindowService.SetClickThrough(_presentationWindow, false);
            _presentationWindow.OutputHost.Children.Remove(MediaFrame);
            _presentationWindow.OutputClosed -= PresentationWindow_OnClosed;
            _presentationWindow.Close();
            _presentationWindow = null;
        }
        if (_overlayWindow is not null)
        {
            FullscreenWindowService.SetClickThrough(_overlayWindow, false);
            _overlayWindow.OverlayHost.Children.Remove(PresentationOverlay);
            _overlayWindow.OverlayHost.Children.Remove(BlackoutOverlay);
            _overlayWindow.Close();
            _overlayWindow = null;
        }
        _isReturningFromPresentation = false;
        PreviewContentGrid.Children.Add(MediaFrame);
        RootLayout.Children.Add(PresentationOverlay);
        RootLayout.Children.Add(BlackoutOverlay);
        MediaFrame.Margin = new Thickness(0);
        MediaFrame.CornerRadius = new CornerRadius(8);
        MediaFrame.BorderThickness = new Thickness(1);
        StartPresentationButton.Content = "演播开始！";
        ClearAllButton.IsEnabled = true;
        PgmBlackoutOverlay.Visibility = Visibility.Collapsed;
        Activate();
        UpdateDashboard();
        UpdatePgmPanel();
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
        if (e.AddedItems.OfType<SceneDefinition>().FirstOrDefault() is { } scene)
            PreviewScene(scene);
    }

    private void PreviewScene(SceneDefinition scene)
    {
        StopPvwPreview();
        _pvwScene = scene;
        _pvwDuration = null;
        _pvwPreviewDuration = null;
        _pvwSeekPosition = null;
        _pendingStartPosition = null;
        _pendingStartSceneId = null;
        PvwPreviewAspect.AspectRatio = GetSceneAspectRatio(scene);
        PvwVolumeSlider.Value = scene.Volume;
        PvwSceneTitle.Text = scene.Name;
        PvwTitleText.Text = scene.IdLabel;
        SetPvwMeta(scene);
        RefreshPvwInfo();
        PvwPlaceholderText.Visibility = Visibility.Collapsed;
        PvwThumbnail.Source = null;
        PvwThumbnail.Visibility = Visibility.Collapsed;
        PvwVideoView.Visibility = Visibility.Collapsed;
        PvwTextPreview.Visibility = Visibility.Collapsed;
        PvwTextPreview.Text = string.Empty;
        PvwProgressPanel.Visibility = scene.IsMediaScene ? Visibility.Visible : Visibility.Collapsed;
        UpdatePvwProgressDisplay(TimeSpan.Zero, null);

        if (scene.IsMissing)
        {
            ++_pvwThumbnailSequence;
            PvwPlaceholderText.Text = $"MISSING · {scene.MissingReason}";
            PvwPlaceholderText.Visibility = Visibility.Visible;
            UpdateMediaButtonLabels();
            return;
        }

        var sequence = ++_pvwThumbnailSequence;
        if (scene.IsMediaScene) _ = LoadDurationAsync(scene, sequence);
        if (scene.IsVideoScene)
        {
            if (IsSceneOnAir(scene))
                _ = LoadThumbnailAsync(scene, sequence, PvwThumbnail, PvwPlaceholderText, () => _pvwThumbnailSequence);
            else
                StartPvwPreview(scene);
        }
        else if (scene.IsAudioScene)
        {
            if (!IsSceneOnAir(scene)) StartPvwPreview(scene);
        }
        else if (scene.SourceKind == SceneSourceKind.Image)
            ShowImageThumbnail(scene.Source, PvwThumbnail, PvwPlaceholderText);
        else if (scene.SourceKind == SceneSourceKind.Text)
        {
            PvwTextPreview.Text = Shorten(scene.Source, 320);
            PvwTextPreview.Visibility = Visibility.Visible;
        }
        else
        {
            PvwPlaceholderText.Text = DescribeKind(scene);
            PvwPlaceholderText.Visibility = Visibility.Visible;
        }
        UpdateMediaButtonLabels();
    }

    private async void StartPvwPreview(SceneDefinition scene, bool startPaused = true)
    {
        if (!scene.IsMediaScene) return;
        string path;
        try
        {
            path = Path.GetFullPath(scene.Source);
        }
        catch (Exception ex)
        {
            PvwPlaceholderText.Text = $"PVW 预览路径无效：{Shorten(ex.Message, 50)}";
            PvwPlaceholderText.Visibility = Visibility.Visible;
            return;
        }
        if (!File.Exists(path))
        {
            PvwPlaceholderText.Text = "媒体文件不存在";
            PvwPlaceholderText.Visibility = Visibility.Visible;
            return;
        }

        var cue = _pvwSeekPosition ?? TimeSpan.Zero;
        var startAudible = !startPaused && scene.IsAudioScene && !HasAudiblePgmOutput();
        StopPvwPreview();
        _pvwPreviewAudible = startAudible;
        var generation = ++_pvwPreviewGeneration;
        PvwThumbnail.Visibility = Visibility.Collapsed;
        PvwTextPreview.Visibility = Visibility.Collapsed;
        PvwPlaceholderText.Text = scene.IsVideoScene ? "正在载入预览…" : "正在载入音频预览…";
        PvwPlaceholderText.Visibility = Visibility.Visible;

        MediaPlayer? player = null;
        var assigned = false;
        try
        {
            var settings = _appSettings;
            MediaLogService.Write($"PVW 播放器创建开始：{path}");
            player = await Task.Run(() =>
                new MediaPlayer(_libVlc) { Volume = 0, Mute = true });
            MediaLogService.Write($"PVW 播放器创建完成：{path}");
            if (generation != _pvwPreviewGeneration || _pvwScene?.Id != scene.Id)
            {
                DisposePreviewPlayer(player);
                return;
            }

            _pvwPreviewState = new MediaPlayerStateCache();
            _pvwPreviewState.Attach(player);
            _pvwPreviewPlayer = player;
            assigned = true;
            _pvwPreviewSceneId = scene.Id;
            PvwVideoView.MediaPlayer = player;
            PvwVideoView.Visibility = scene.IsVideoScene ? Visibility.Visible : Visibility.Collapsed;
            MediaLogService.Write($"PVW 视图已挂载：{path} video={scene.IsVideoScene}");

            player.EncounteredError += (_, _) => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (generation != _pvwPreviewGeneration) return;
                MediaLogService.Write($"PVW 预览播放失败：{scene.Source}");
                if (_pvwScene?.Id == scene.Id)
                {
                    PvwPlaceholderText.Text = "PVW 预览无法播放，可推入 PGM 重试";
                    PvwPlaceholderText.Visibility = Visibility.Visible;
                }
            }));
            player.EndReached += (_, _) => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (generation != _pvwPreviewGeneration || !ReferenceEquals(_pvwPreviewPlayer, player)) return;
                var end = _pvwPreviewState.LengthMs > 0
                    ? TimeSpan.FromMilliseconds(_pvwPreviewState.LengthMs)
                    : _pvwPreviewDuration ?? TimeSpan.Zero;
                _pvwSeekPosition = end;
                UpdatePvwProgressDisplay(end, end);
                UpdateMediaButtonLabels();
            }));

            var initialized = 0;
            player.Playing += (_, _) =>
            {
                if (Interlocked.Exchange(ref initialized, 1) != 0) return;
                _ = Task.Run(() =>
                {
                    try
                    {
                        if (cue > TimeSpan.Zero) player.Time = (long)cue.TotalMilliseconds;
                        if (startPaused) player.Pause();
                        if (startAudible)
                            SetPvwPreviewAudible(player, scene.Id, generation, true);
                    }
                    catch (Exception ex)
                    {
                        MediaLogService.Write($"PVW 首帧定格失败：{ex.GetType().Name}: {ex.Message}");
                    }
                });
                if (scene.IsVideoScene)
                {
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (generation != _pvwPreviewGeneration || !ReferenceEquals(_pvwPreviewPlayer, player)) return;
                        PvwVideoView.Visibility = Visibility.Visible;
                        PvwPlaceholderText.Visibility = Visibility.Collapsed;
                    }));
                }
            };

            var played = await Task.Run(() =>
            {
                using var media = new Media(_libVlc, path, FromType.FromPath);
                if (!scene.IsAudioScene) media.AddOption(":no-audio");
                AudioOutputCatalog.ConfigureMedia(media, settings, $"PVW预览 · {scene.Id} · {(startAudible ? "预听" : "静音")}");
                return player.Play(media);
            });
            if (generation != _pvwPreviewGeneration || !ReferenceEquals(_pvwPreviewPlayer, player))
                return;
            if (!played)
            {
                MediaLogService.Write($"PVW 预览无法开始：{path}");
                StopPvwPreview();
                PvwPlaceholderText.Text = "PVW 预览无法开始，可推入 PGM 重试";
                PvwPlaceholderText.Visibility = Visibility.Visible;
                return;
            }
            if (scene.IsAudioScene)
            {
                PvwPlaceholderText.Text = startPaused
                    ? "音频预览已就绪 · 默认静音，点击 ▶ 预听"
                    : startAudible ? "音频预听播放中" : "PGM 正在输出音频 · PVW 预听保持静音";
                PvwPlaceholderText.Visibility = startPaused ? Visibility.Visible : Visibility.Collapsed;
            }
            MediaLogService.Write($"PVW 预览开始：{path} · 输出={AudioOutputCatalog.Describe(_appSettings)} · " +
                                  $"audible={startAudible} video={scene.IsVideoScene}");
        }
        catch (Exception ex)
        {
            if (player is not null && !assigned) DisposePreviewPlayer(player);
            if (generation != _pvwPreviewGeneration) return;
            if (assigned && ReferenceEquals(_pvwPreviewPlayer, player)) StopPvwPreview();
            MediaLogService.Write($"PVW 预览异常：{scene.Source} {ex.GetType().Name}: {ex.Message}");
            PvwPlaceholderText.Text = $"PVW 预览失败：{Shorten(ex.Message, 60)}";
            PvwPlaceholderText.Visibility = Visibility.Visible;
        }
    }

    private void StopPvwPreview()
    {
        ++_pvwPreviewGeneration;
        var player = _pvwPreviewPlayer;
        _pvwPreviewPlayer = null;
        _pvwPreviewSceneId = null;
        _pvwPreviewAudible = false;
        _pvwPreviewState = new MediaPlayerStateCache();
        PvwVideoView.MediaPlayer = null;
        PvwVideoView.Visibility = Visibility.Collapsed;
        if (player is not null) DisposePreviewPlayer(player);
    }

    private static void DisposePreviewPlayer(MediaPlayer player)
    {
        _ = MediaPlayerRelease.Release(player, "PVW 预览");
    }

    private bool HasAudiblePgmOutput()
    {
        if (_activeAudioScene is not null && (_audioPlayback.IsPlaying || _audioPlayback.IsLoading))
            return true;
        foreach (var (sceneId, playback) in _videoPlayers)
        {
            if (!playback.State.IsPlaying) continue;
            var scene = _scenes.FirstOrDefault(item => item.Id == sceneId);
            if (scene is null || _activeVisualScene?.Id == sceneId || scene.VideoAudioToBus)
                return true;
        }
        return false;
    }

    private void SetPvwPreviewAudible(MediaPlayer player, string sceneId, int generation, bool audible)
    {
        _ = Task.Run(() =>
        {
            try
            {
                if (generation != Volatile.Read(ref _pvwPreviewGeneration) ||
                    !ReferenceEquals(Volatile.Read(ref _pvwPreviewPlayer), player)) return;
                var scene = _scenes.FirstOrDefault(item => item.Id == sceneId);
                if (audible && (scene is null || !scene.IsAudioScene))
                    audible = false;
                var volume = audible ? ToVlcVolume(scene?.Volume ?? 1) : 0;
                player.Volume = volume;
                player.Mute = !audible;
                MediaLogService.Write($"PVW 预览音频：{sceneId} audible={audible} volume={volume}");
            }
            catch (Exception ex)
            {
                MediaLogService.Write($"PVW 预览静音设置失败：{ex.GetType().Name}: {ex.Message}");
            }
        });
    }

    private void UpdatePvwProgressDisplay(TimeSpan time, TimeSpan? duration)
    {
        var length = duration ?? _pvwPreviewDuration ?? _pvwDuration ?? TimeSpan.Zero;
        if (length < time) length = time;
        _updatingPvwProgress = true;
        PvwProgressSlider.Maximum = Math.Max(1, length.TotalSeconds);
        PvwProgressSlider.Value = Math.Clamp(time.TotalSeconds, 0, PvwProgressSlider.Maximum);
        PvwProgressTime.Text = $"{FormatClock(time)} / {(length > TimeSpan.Zero ? FormatClock(length) : "00:00:00")}";
        _updatingPvwProgress = false;
    }

    private void SeekPvwPreview(TimeSpan position)
    {
        if (_pvwScene is null) return;
        _pvwSeekPosition = position;
        _pvwPreviewAudible = false;
        if (_pvwPreviewPlayer is not null)
        {
            var player = _pvwPreviewPlayer;
            var target = Math.Max(0, (long)position.TotalMilliseconds);
            SetPvwPreviewAudible(player, _pvwPreviewSceneId ?? _pvwScene.Id, _pvwPreviewGeneration, false);
            _ = Task.Run(() =>
            {
                try
                {
                    player.Pause();
                    player.Time = target;
                }
                catch (Exception ex)
                {
                    MediaLogService.Write($"PVW 定位失败：{ex.GetType().Name}: {ex.Message}");
                }
            });
        }
        else if (IsSceneOnAir(_pvwScene))
        {
            if (_activeAudioScene?.Id == _pvwScene.Id &&
                (_audioPlayback.HasPlayer || _audioPlayback.IsLoading))
                _audioPlayback.Seek(position);
            else if (_videoPlayers.TryGetValue(_pvwScene.Id, out var playback))
                SeekVideo(playback, position);
        }
        UpdatePvwProgressDisplay(position, _pvwPreviewDuration ?? _pvwDuration);
        UpdateMediaButtonLabels();
        StatusText.Text = $"PVW 已定格在 {FormatClock(position)}；推入 PGM 后从此处继续。";
    }

    private void StepPvwFrame(int direction)
    {
        if (_pvwPreviewPlayer is not { } player)
        {
            StepVideoFrame(_pvwScene, direction);
            return;
        }
        var generation = _pvwPreviewGeneration;
        var name = _pvwScene?.Name;
        _ = Task.Run(() =>
        {
            try
            {
                player.Pause();
                if (direction > 0)
                {
                    player.NextFrame();
                }
                else
                {
                    var fps = player.Fps > 0 ? player.Fps : 25;
                    var step = (long)Math.Max(1, Math.Round(1000.0 / fps));
                    player.Time = Math.Max(0, player.Time - step);
                }
                var position = TimeSpan.FromMilliseconds(Math.Max(0, player.Time));
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (generation != _pvwPreviewGeneration) return;
                    _pvwSeekPosition = position;
                    UpdatePvwProgressDisplay(position, _pvwPreviewDuration);
                    UpdateMediaButtonLabels();
                    StatusText.Text = direction > 0
                        ? $"PVW 前进一帧：{name}"
                        : $"PVW 后退一帧：{name}";
                }));
            }
            catch (Exception ex)
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (generation == _pvwPreviewGeneration)
                        StatusText.Text = $"PVW 逐帧操作失败：{ex.Message}";
                }));
            }
        });
    }

    private void SetPendingStartPosition(SceneDefinition scene, TimeSpan position)
    {
        _pendingStartSceneId = scene.Id;
        _pendingStartPosition = position;
    }

    private TimeSpan? TakePendingStartPosition(SceneDefinition scene)
    {
        if (!string.Equals(_pendingStartSceneId, scene.Id, StringComparison.OrdinalIgnoreCase))
            return null;
        var position = _pendingStartPosition;
        _pendingStartSceneId = null;
        _pendingStartPosition = null;
        return position;
    }

    private async Task LoadThumbnailAsync(SceneDefinition scene, int sequence, System.Windows.Controls.Image target,
        TextBlock hint, Func<int> currentSequence)
    {
        if (_videoPlayers.ContainsKey(scene.Id))
        {
            hint.Text = "视频播放中";
            hint.Visibility = Visibility.Visible;
            target.Visibility = Visibility.Collapsed;
            return;
        }
        hint.Text = "正在生成视频缩略图...";
        hint.Visibility = Visibility.Visible;
        target.Visibility = Visibility.Collapsed;
        var path = await _thumbnailService.GetThumbnailAsync(scene.Source);
        if (sequence != currentSequence()) return;
        if (_videoPlayers.ContainsKey(scene.Id))
        {
            hint.Text = "视频播放中";
            hint.Visibility = Visibility.Visible;
            return;
        }
        var bitmap = TryLoadBitmap(path);
        if (bitmap is null)
        {
            hint.Text = "视频缩略图不可用";
            return;
        }
        target.Source = bitmap;
        target.Visibility = Visibility.Visible;
        hint.Visibility = Visibility.Collapsed;
    }

    private void ShowImageThumbnail(string source, System.Windows.Controls.Image target, TextBlock hint)
    {
        var bitmap = TryLoadBitmap(source);
        if (bitmap is null)
        {
            hint.Text = "图片无法加载";
            hint.Visibility = Visibility.Visible;
            return;
        }
        target.Source = bitmap;
        target.Visibility = Visibility.Visible;
        hint.Visibility = Visibility.Collapsed;
    }

    private async Task LoadDurationAsync(SceneDefinition scene, int sequence)
    {
        var duration = await _thumbnailService.GetDurationAsync(scene.Source);
        if (sequence != _pvwThumbnailSequence || _pvwScene?.Id != scene.Id || duration is not { } value) return;
        _pvwDuration = value;
        RefreshPvwInfo();
    }

    private void SetPvwMeta(SceneDefinition scene)
    {
        PvwSceneMeta.Inlines.Clear();
        PvwSceneMeta.Inlines.Add(new Run(DescribeKind(scene))
        {
            Foreground = KindBrush(scene.SourceKind),
            FontWeight = FontWeights.SemiBold
        });
        PvwSceneMeta.Inlines.Add(new Run("  ·  ") { Foreground = LabelBrush });
        PvwSceneMeta.Inlines.Add(new Run(scene.IdLabel) { Foreground = YellowBrush, FontWeight = FontWeights.SemiBold });
        PvwSceneMeta.Inlines.Add(new Run("  ·  ") { Foreground = LabelBrush });
        PvwSceneMeta.Inlines.Add(new Run(scene.Shortcut) { Foreground = CyanBrush });
        PvwSceneMeta.Inlines.Add(new Run("  ·  ") { Foreground = LabelBrush });
        PvwSceneMeta.Inlines.Add(new Run(DescribeAspectRatio(scene)) { Foreground = PurpleBrush });
    }

    private void RefreshPvwInfo()
    {
        PvwSceneInfo.Inlines.Clear();
        var scene = _pvwScene;
        if (scene is null) return;

        AddInfoLine(PvwSceneInfo, "类型  ", DescribeKind(scene), KindBrush(scene.SourceKind));
        switch (scene.SourceKind)
        {
            case SceneSourceKind.LocalMedia:
                AddInfoLine(PvwSceneInfo, "文件  ", Shorten(scene.Source, 58), ValueBrush);
                AddInfoLine(PvwSceneInfo, "时长  ", _pvwDuration is { } duration ? FormatClock(duration) : "读取中…", OrangeBrush);
                AddInfoLine(PvwSceneInfo, "音量  ", $"{Math.Round(scene.Volume * 100)}%", ValueBrush);
                break;
            case SceneSourceKind.Image:
                AddInfoLine(PvwSceneInfo, "图片  ", Shorten(scene.Source, 58), ValueBrush);
                break;
            case SceneSourceKind.Text:
                AddInfoLine(PvwSceneInfo, "模式  ", scene.TextOverlay ? "叠加输出" : "独占全屏", PurpleBrush);
                AddInfoLine(PvwSceneInfo, "格式  ", scene.TextMarkdown ? "Markdown" : "纯文本", CyanBrush);
                AddInfoLine(PvwSceneInfo, "字号  ", $"{Math.Round(scene.TextFontSize)} px", OrangeBrush);
                AddInfoLine(PvwSceneInfo, "颜色  ", scene.TextColor, ValueBrush);
                break;
            case SceneSourceKind.Url:
                AddInfoLine(PvwSceneInfo, "网址  ", Shorten(scene.Source, 58), CyanBrush);
                break;
            case SceneSourceKind.ExternalWindow:
                AddInfoLine(PvwSceneInfo, "窗口  ", Shorten(scene.Source, 58), ValueBrush);
                break;
            default:
                AddInfoLine(PvwSceneInfo, "来源  ", Shorten(scene.Source, 58), ValueBrush);
                break;
        }

        if (scene.AutoAdvance || HasManualNextScene(scene))
        {
            var next = ResolveNextScene(scene);
            AddInfoLine(PvwSceneInfo, "下一场景  ",
                next is null ? "未配置 / 引用失效" : $"{next.IdLabel} {next.Name}",
                next is null ? RedBrush : GreenBrush);
        }
        AddInfoLine(PvwSceneInfo, "描述  ", Shorten(scene.Description, 58), LabelBrush);
    }

    private void RefreshPgmInfo()
    {
        PgmStatusMeta.Inlines.Clear();
        PgmStatusDetail.Inlines.Clear();

        if (_isBlackout)
        {
            PgmStatusTitle.Text = "黑场";
            AddInfoLine(PgmStatusMeta, "状态  ", "输出保持黑场，演播模式未退出", RedBrush);
            AddInfoLine(PgmStatusDetail, "恢复  ", $"按 {_appSettings.BlackoutShortcut} 或场景快捷键", YellowBrush);
            UpdatePgmStatusTooltip();
            return;
        }

        var visual = _activeVisualScene;
        if (visual is null)
        {
            PgmStatusTitle.Text = "保底画面";
            AddInfoLine(PgmStatusMeta, "类型  ", "常驻安全底图", GreenBrush);
            AddInfoLine(PgmStatusDetail, "状态  ",
                _textOverlayScene is null ? "输出常驻保底图片" : $"叠加文字：{_textOverlayScene.Name}",
                _textOverlayScene is null ? ValueBrush : PurpleBrush);
        }
        else
        {
            PgmStatusTitle.Text = visual.Name;
            PgmStatusMeta.Inlines.Add(new Run(DescribeKind(visual)) { Foreground = KindBrush(visual.SourceKind), FontWeight = FontWeights.SemiBold });
            PgmStatusMeta.Inlines.Add(new Run("  ·  ") { Foreground = LabelBrush });
            PgmStatusMeta.Inlines.Add(new Run(visual.IdLabel) { Foreground = YellowBrush, FontWeight = FontWeights.SemiBold });
            PgmStatusMeta.Inlines.Add(new Run("  ·  ") { Foreground = LabelBrush });
            PgmStatusMeta.Inlines.Add(new Run(visual.Shortcut) { Foreground = CyanBrush });

            AddInfoLine(PgmStatusDetail, "来源  ", Shorten(visual.Source, 52), ValueBrush);
            if (visual.IsVideoScene && _videoPlayers.TryGetValue(visual.Id, out var playback))
            {
                var time = TimeSpan.FromMilliseconds(Math.Max(0, playback.State.TimeMs));
                var length = TimeSpan.FromMilliseconds(Math.Max(0, playback.State.LengthMs));
                AddInfoLine(PgmStatusDetail, "进度  ", $"{FormatClock(time)} / {FormatClock(length)}", OrangeBrush);
            }
            AddInfoLine(PgmStatusDetail, "音量  ", $"{Math.Round(visual.Volume * 100)}%", ValueBrush);
            AddInfoLine(PgmStatusDetail, "画面  ", DescribeAspectRatio(visual), CyanBrush);
            if (!string.IsNullOrWhiteSpace(visual.Description))
                AddInfoLine(PgmStatusDetail, "描述  ", visual.Description, LabelBrush);
            if (visual.AutoAdvance || HasManualNextScene(visual))
            {
                var next = ResolveNextScene(visual);
                AddInfoLine(PgmStatusDetail, "下一场景  ",
                    next is null ? "未配置 / 引用失效" : $"{next.IdLabel} {next.Name}",
                    next is null ? RedBrush : GreenBrush);
            }
            if (_textOverlayScene is not null)
                AddInfoLine(PgmStatusDetail, "叠加文字  ", _textOverlayScene.Name, PurpleBrush);
        }

        if (_activeAudioScene is not null)
            AddInfoLine(PgmStatusDetail, "音频  ", _activeAudioScene.Name, CyanBrush);
        UpdatePgmStatusTooltip();
    }

    private void UpdatePgmStatusTooltip()
    {
        var text = new System.Text.StringBuilder();
        foreach (var inline in PgmStatusDetail.Inlines)
        {
            if (inline is LineBreak) text.AppendLine();
            else if (inline is Run run) text.Append(run.Text);
        }
        var details = text.ToString().TrimEnd();
        PgmStatusPanel.ToolTip = details.Length == 0
            ? $"PGM · {PgmStatusTitle.Text}"
            : $"PGM · {PgmStatusTitle.Text}\n\n{details}";
    }

    private static void AddInfoLine(TextBlock target, string label, string value, Brush valueBrush)
    {
        value = Shorten(value, 72);
        if (target.Inlines.Count > 0) target.Inlines.Add(new LineBreak());
        target.Inlines.Add(new Run(label) { Foreground = LabelBrush, FontSize = 11.5 });
        target.Inlines.Add(new Run(value) { Foreground = valueBrush, FontSize = 13.5 });
    }

    private static Brush KindBrush(SceneSourceKind kind) => kind switch
    {
        SceneSourceKind.LocalMedia => PurpleBrush,
        SceneSourceKind.Image => GreenBrush,
        SceneSourceKind.Text => OrangeBrush,
        SceneSourceKind.Url => CyanBrush,
        SceneSourceKind.ExternalWindow => YellowBrush,
        SceneSourceKind.Application => YellowBrush,
        _ => ValueBrush
    };

    private static double GetSceneAspectRatio(SceneDefinition? scene)
    {
        if (scene is null) return 16d / 9d;
        var ratio = scene.AspectRatio switch
        {
            SceneAspectRatio.Ratio4x3 => 4d / 3d,
            SceneAspectRatio.Ratio9x16 => 9d / 16d,
            SceneAspectRatio.Ratio1x1 => 1d,
            SceneAspectRatio.FollowSource => GetSourceAspectRatio(scene),
            _ => 16d / 9d
        };
        return double.IsFinite(ratio) && ratio > 0 ? ratio : 16d / 9d;
    }

    private static double GetSourceAspectRatio(SceneDefinition scene)
    {
        if (scene.Thumbnail is BitmapSource bitmap && bitmap.PixelWidth > 0 && bitmap.PixelHeight > 0)
            return bitmap.PixelWidth / (double)bitmap.PixelHeight;
        return 16d / 9d;
    }

    private static string DescribeAspectRatio(SceneDefinition scene) =>
        scene.AspectRatio == SceneAspectRatio.FollowSource
            ? $"按素材（{GetSceneAspectRatio(scene):0.##}:1）"
            : SceneAspectRatioInfo.GetLabel(scene.AspectRatio);

    private void RefreshAspectRatioForScene(SceneDefinition scene)
    {
        if (_pvwScene?.Id == scene.Id)
            PvwPreviewAspect.AspectRatio = GetSceneAspectRatio(scene);
        if (_activeVisualScene?.Id == scene.Id)
        {
            PgmPreviewAspect.AspectRatio = GetSceneAspectRatio(scene);
            if (_isPresentationMode && _presentationWindow is not null)
                _presentationWindow.OutputAspect.AspectRatio = GetSceneAspectRatio(scene);
        }
    }

    private static Brush FrozenBrush(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    private static Brush LoadBrush(int percent) =>
        percent >= 90 ? LoadCriticalBrush : percent >= 70 ? LoadWarningBrush : LoadNormalBrush;

    private static BitmapImage? TryLoadBitmap(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
        try
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.UriSource = new Uri(path, UriKind.Absolute);
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or UriFormatException or NotSupportedException)
        {
            return null;
        }
    }

    private async Task LoadSceneThumbnailsAsync()
    {
        _thumbnailLoadCts?.Cancel();
        var cts = new CancellationTokenSource();
        _thumbnailLoadCts = cts;
        foreach (var scene in _scenes.ToArray())
        {
            if (cts.IsCancellationRequested) return;
            await LoadSceneThumbnailAsync(scene, cts.Token);
        }
    }

    private async Task LoadSceneThumbnailAsync(SceneDefinition scene, CancellationToken token = default)
    {
        try
        {
            if (scene.SourceKind == SceneSourceKind.Image)
            {
                scene.Thumbnail = await Task.Run(() => TryLoadBitmap(scene.Source));
                RefreshAspectRatioForScene(scene);
                return;
            }
            if (!scene.IsVideoScene) return;
            if (_videoPlayers.ContainsKey(scene.Id)) return;
            var path = await _thumbnailService.GetThumbnailAsync(scene.Source);
            if (token.IsCancellationRequested || !_scenes.Contains(scene)) return;
            scene.Thumbnail = TryLoadBitmap(path);
            RefreshAspectRatioForScene(scene);
        }
        catch (Exception)
        {
            // 缩略图失败不影响节目使用。
        }
    }

    private static string DescribeKind(SceneDefinition scene) => scene.SourceKind switch
    {
        SceneSourceKind.LocalMedia => scene.IsAudioScene ? "音频" : "视频",
        SceneSourceKind.Image => "图片",
        SceneSourceKind.Text => scene.TextOverlay ? "文字 · 叠加" : "文字 · 独占",
        SceneSourceKind.Url => "网页",
        SceneSourceKind.ExternalWindow => "外部窗口",
        SceneSourceKind.Application => "应用程序",
        _ => "占位"
    };

    private static string DescribeScene(SceneDefinition scene)
    {
        var lines = new List<string>();
        switch (scene.SourceKind)
        {
            case SceneSourceKind.LocalMedia:
                lines.Add($"文件：{scene.Source}");
                lines.Add($"音量：{Math.Round(scene.Volume * 100)}%");
                if (scene.IsAudioScene && scene.ContinueAudioOnSceneSwitch) lines.Add("切场后续播");
                if (scene.IsVideoScene && scene.ContinueVideoOnSceneSwitch) lines.Add("切场后续播");
                break;
            case SceneSourceKind.ExternalWindow:
                lines.Add($"窗口标题：{scene.Source}");
                if (!string.IsNullOrWhiteSpace(scene.ExternalWindowProcessName))
                    lines.Add($"进程：{scene.ExternalWindowProcessName}");
                break;
            case SceneSourceKind.Text:
                lines.Add(Shorten(scene.Source, 160));
                break;
            default:
                lines.Add(scene.Source);
                break;
        }
        if (scene.AutoAdvance && !string.IsNullOrWhiteSpace(scene.NextSceneId))
            lines.Add($"播放完成后推入：#{scene.NextSceneId}");
        return string.Join("\n", lines);
    }

    private static string Shorten(string text, int max)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        var normalized = text.Replace("\r", " ").Replace("\n", " ");
        return normalized.Length <= max ? normalized : normalized[..max] + "…";
    }

    private bool IsSceneOnAir(SceneDefinition scene) =>
        _activeVisualScene?.Id == scene.Id ||
        _activeAudioScene?.Id == scene.Id ||
        _textOverlayScene?.Id == scene.Id ||
        _pendingActivationScene?.Id == scene.Id ||
        _sceneHiddenForTransition?.Id == scene.Id;

    private bool ValidateNextScene(SceneDefinition scene)
    {
        if (!scene.AutoAdvance) return true;
        if (string.IsNullOrWhiteSpace(scene.NextSceneId))
        {
            MessageBox.Show(this, "已开启“播放完成后自动切换”，请选择下一场景。", "下一场景无效", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
        var next = _scenes.FirstOrDefault(item => item.Id == scene.NextSceneId);
        if (next is null)
        {
            MessageBox.Show(this, $"找不到节目 ID“{scene.NextSceneId}”，请重新选择。", "下一场景无效", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
        if (next.Id == scene.Id)
        {
            MessageBox.Show(this, "下一场景不能指向当前节目自身。", "下一场景无效", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
        if (scene.IsAudioScene && !next.IsAudioScene)
        {
            MessageBox.Show(this, "音频节目的下一场景只能是音频节目，避免与视觉节目链冲突。", "下一场景无效", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
        if (!scene.IsAudioScene && next.IsAudioScene)
        {
            MessageBox.Show(this, "视频节目的下一场景不能是音频节目；音频请通过独立音频链调度。", "下一场景无效", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
        return true;
    }

    private SceneDefinition? ResolveNextScene(SceneDefinition scene)
    {
        if (_manualNextScene is not null &&
            string.Equals(_manualNextSceneOwnerId, scene.Id, StringComparison.OrdinalIgnoreCase) &&
            _scenes.Contains(_manualNextScene) &&
            _manualNextScene.Id != scene.Id &&
            scene.IsAudioScene == _manualNextScene.IsAudioScene)
        {
            return _manualNextScene;
        }
        return ResolveConfiguredNextScene(scene);
    }

    private SceneDefinition? ResolveConfiguredNextScene(SceneDefinition scene)
    {
        if (string.IsNullOrWhiteSpace(scene.NextSceneId)) return null;
        var next = _scenes.FirstOrDefault(item => item.Id == scene.NextSceneId);
        if (next is null || next.Id == scene.Id) return null;
        if (scene.IsAudioScene != next.IsAudioScene) return null;
        return next;
    }

    private SceneDefinition? CurrentProgramScene() =>
        _activeVisualScene ?? _activeAudioScene;

    private bool HasManualNextScene(SceneDefinition scene) =>
        _manualNextScene is not null &&
        string.Equals(_manualNextSceneOwnerId, scene.Id, StringComparison.OrdinalIgnoreCase);

    private void ClearManualNextFor(SceneDefinition scene)
    {
        if (!string.Equals(_manualNextSceneOwnerId, scene.Id, StringComparison.OrdinalIgnoreCase)) return;
        _manualNextScene = null;
        _manualNextSceneOwnerId = null;
    }

    private void FollowNextScene(SceneDefinition scene)
    {
        var next = ResolveNextScene(scene);
        if (next is null) return;
        if (_editorOpen)
        {
            // 编辑弹窗打开时延迟 PVW 跟随，避免与弹窗保存/删除争抢节目单选择。
            _pendingPvwFollowSceneId = next.Id;
            return;
        }
        SelectPvwScene(next);
    }

    private void SelectPvwScene(SceneDefinition scene)
    {
        if (!_scenes.Contains(scene)) return;
        var index = _scenes.IndexOf(scene);
        if (!ReferenceEquals(SceneList.SelectedItem, scene))
        {
            SceneList.SelectedIndex = index;
            SceneList.ScrollIntoView(scene);
        }
        // ListBox 内部的按钮/滑块可能吞掉选择事件；即使选中项没有变化，
        // 也保证 PVW 与调用方指定的节目一致。
        if (!ReferenceEquals(_pvwScene, scene)) PreviewScene(scene);
    }

    private void ApplyPendingPvwFollow()
    {
        if (_pendingPvwFollowSceneId is not { } id) return;
        _pendingPvwFollowSceneId = null;
        var scene = _scenes.FirstOrDefault(item => item.Id == id);
        if (scene is not null) SelectPvwScene(scene);
    }

    private void PushPreviewToPgm()
    {
        if (_pvwScene is null)
        {
            StatusText.Text = "PVW 为空：请先点击左侧节目条。";
            return;
        }
        if (IsSceneOnAir(_pvwScene))
        {
            StatusText.Text = $"该节目已在 PGM：{_pvwScene.Name}";
            return;
        }
        if (_pvwScene.IsMediaScene && _pvwPreviewPlayer is not null)
        {
            var position = _pvwPreviewState.IsPlaying
                ? TimeSpan.FromMilliseconds(Math.Max(0, _pvwPreviewState.TimeMs))
                : _pvwSeekPosition ?? TimeSpan.FromMilliseconds(Math.Max(0, _pvwPreviewState.TimeMs));
            SetPendingStartPosition(_pvwScene, position);
        }
        else if (_pvwScene.IsMediaScene && _pvwSeekPosition is { } cue)
        {
            SetPendingStartPosition(_pvwScene, cue);
        }
        StopPvwPreview();
        ActivateScene(_pvwScene);
    }

    private void PvwPush_OnClick(object sender, RoutedEventArgs e) => PushPreviewToPgm();

    private void ScenePush_OnClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: SceneDefinition scene }) ActivateScene(scene);
    }

    private void ScenePause_OnClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: SceneDefinition scene }) return;
        if (scene.IsAudioScene && _activeAudioScene?.Id == scene.Id &&
            (_audioPlayback.HasPlayer || _audioPlayback.IsLoading))
        {
            var wasPlaying = _audioPlayback.IsPlaying;
            _audioPlayback.TogglePause();
            StatusText.Text = wasPlaying ? $"音频暂停：{scene.Name}" : $"音频继续：{scene.Name}";
            UpdateMediaButtonLabels();
            return;
        }
        if (_videoPlayers.TryGetValue(scene.Id, out var playback))
        {
            var wasPlaying = playback.State.IsPlaying;
            ToggleVideoPlayback(playback, scene.Name);
            StatusText.Text = wasPlaying ? $"视频暂停：{scene.Name}" : $"视频继续：{scene.Name}";
            UpdateMediaButtonLabels();
            return;
        }
        StatusText.Text = $"“{scene.Name}”尚未播放，请先推入后再控制。";
    }

    private void SceneStop_OnClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: SceneDefinition scene }) return;
        if (scene.IsAudioScene && _activeAudioScene?.Id == scene.Id)
        {
            StopAudioPlayer();
            UpdatePgmPanel();
            StatusText.Text = $"音频已停止：{scene.Name}";
            UpdateMediaButtonLabels();
            return;
        }
        if (_videoPlayers.TryGetValue(scene.Id, out var playback))
        {
            StopAndRemoveVideo(scene.Id, playback);
            if (_activeVisualScene?.Id == scene.Id)
            {
                ClearManualNextFor(scene);
                _activeVisualScene = null;
                ShowSafeBackground();
            }
            UpdatePgmPanel();
            StatusText.Text = $"视频已停止：{scene.Name}";
            UpdateMediaButtonLabels();
            return;
        }
        StatusText.Text = $"“{scene.Name}”当前没有可停止的播放。";
    }

    private void SceneRewind_OnClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: SceneDefinition scene }) return;
        if (scene.IsAudioScene && _activeAudioScene?.Id == scene.Id &&
            (_audioPlayback.HasPlayer || _audioPlayback.IsLoading))
        {
            _audioPlayback.Seek(TimeSpan.Zero);
            StatusText.Text = $"音频已回到起点：{scene.Name}";
            UpdateMediaButtonLabels();
            return;
        }
        if (_videoPlayers.TryGetValue(scene.Id, out var playback))
        {
            SeekVideo(playback, TimeSpan.Zero);
            StatusText.Text = $"视频已回到初始帧：{scene.Name}";
            UpdateMediaButtonLabels();
            return;
        }
        StatusText.Text = $"“{scene.Name}”尚未播放，请先推入后再控制。";
    }

    private void SceneVolume_OnValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (sender is not Slider { IsLoaded: true } slider || slider.DataContext is not SceneDefinition scene) return;
        scene.Volume = slider.Value;
        if (_activeAudioScene?.Id == scene.Id && (_audioPlayback.HasPlayer || _audioPlayback.IsLoading))
            _audioPlayback.SetVolume(scene.Volume);
        if (_videoPlayers.TryGetValue(scene.Id, out var playback) && playback.State.IsPlaying)
        {
            var audible = _activeVisualScene?.Id == scene.Id || scene.VideoAudioToBus;
            var player = playback.Player;
            var volume = audible ? ToVlcVolume(scene.Volume) : 0;
            _ = Task.Run(() => { try { player.Volume = volume; } catch { } });
        }
    }

    private void PgmAudioPause_OnClick(object sender, RoutedEventArgs e)
    {
        if (_activeAudioScene is null || !(_audioPlayback.HasPlayer || _audioPlayback.IsLoading)) return;
        var wasPlaying = _audioPlayback.IsPlaying;
        _audioPlayback.TogglePause();
        StatusText.Text = wasPlaying
            ? $"音频暂停：{_activeAudioScene.Name}"
            : $"音频继续：{_activeAudioScene.Name}";
        UpdateMediaButtonLabels();
    }

    private void PgmAudioStop_OnClick(object sender, RoutedEventArgs e)
    {
        if (_activeAudioScene is null) return;
        var name = _activeAudioScene.Name;
        StopAudioPlayer();
        UpdatePgmPanel();
        StatusText.Text = $"音频已停止：{name}";
        UpdateMediaButtonLabels();
    }

    private void PgmAudioRewind_OnClick(object sender, RoutedEventArgs e)
    {
        if (_activeAudioScene is null || !(_audioPlayback.HasPlayer || _audioPlayback.IsLoading)) return;
        _audioPlayback.Seek(TimeSpan.Zero);
        StatusText.Text = $"音频已回到起点：{_activeAudioScene.Name}";
        UpdateMediaButtonLabels();
    }

    private void PvwVolume_OnValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_pvwScene is null) return;
        _pvwScene.Volume = e.NewValue;
        if (_activeAudioScene?.Id == _pvwScene.Id && (_audioPlayback.HasPlayer || _audioPlayback.IsLoading))
            _audioPlayback.SetVolume(e.NewValue);
        if (_videoPlayers.TryGetValue(_pvwScene.Id, out var playback) && playback.State.IsPlaying)
        {
            var audible = _activeVisualScene?.Id == _pvwScene.Id || _pvwScene.VideoAudioToBus;
            var player = playback.Player;
            var volume = audible ? ToVlcVolume(e.NewValue) : 0;
            _ = Task.Run(() => { try { player.Volume = volume; } catch { } });
        }
        if (_pvwPreviewPlayer is not null && _pvwPreviewAudible && _pvwScene.IsAudioScene)
        {
            var preview = _pvwPreviewPlayer;
            var volume = ToVlcVolume(e.NewValue);
            _ = Task.Run(() => { try { preview.Volume = volume; } catch { } });
        }
    }

    private void PvwProgress_OnValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_updatingPvwProgress) return;
        if (_pvwProgressDragging)
        {
            var position = TimeSpan.FromSeconds(Math.Max(0, e.NewValue));
            PvwProgressTime.Text =
                $"{FormatClock(position)} / {FormatClock(_pvwPreviewDuration ?? _pvwDuration ?? TimeSpan.Zero)}";
            return;
        }
        SeekPvwPreview(TimeSpan.FromSeconds(Math.Max(0, e.NewValue)));
    }

    private void PvwPause_OnClick(object sender, RoutedEventArgs e)
    {
        if (_pvwScene is null) return;
        var audioPreviewPlaying = _pvwPreviewPlayer is not null &&
                                  _pvwPreviewAudible && _pvwPreviewState.IsPlaying;
        if (_pvwScene.IsAudioScene && !audioPreviewPlaying && HasAudiblePgmOutput())
        {
            StatusText.Text = "PGM 正在输出音频/视频，PVW 预听已保持静音；请先停止 PGM 音频再预听，避免抢占音频设备。";
            return;
        }
        if (_pvwPreviewPlayer is not null)
        {
            var preview = _pvwPreviewPlayer;
            var wasPlaying = _pvwPreviewState.IsPlaying;
            if (wasPlaying)
            {
                _pvwSeekPosition = TimeSpan.FromMilliseconds(Math.Max(0, _pvwPreviewState.TimeMs));
                _pvwPreviewAudible = false;
                SetPvwPreviewAudible(preview, _pvwPreviewSceneId ?? _pvwScene.Id,
                    _pvwPreviewGeneration, false);
                _ = Task.Run(() => { try { preview.Pause(); } catch { } });
                StatusText.Text = $"PVW 预览暂停：{_pvwScene.Name}";
            }
            else
            {
                var length = _pvwPreviewState.LengthMs;
                var time = _pvwPreviewState.TimeMs;
                var previewScene = _pvwScene;
                var previewGeneration = _pvwPreviewGeneration;
                _ = Task.Run(() =>
                {
                    try
                    {
                        if (length > 0 && time >= length - 500) preview.Time = 0;
                        preview.Play();
                        if (previewScene.IsAudioScene)
                            SetPvwPreviewAudible(preview, previewScene.Id, previewGeneration, true);
                    }
                    catch (Exception ex)
                    {
                        MediaLogService.Write($"PVW 预览继续失败：{ex.GetType().Name}: {ex.Message}");
                    }
                });
                _pvwPreviewAudible = previewScene.IsAudioScene;
                StatusText.Text = $"PVW 预览播放：{_pvwScene.Name}（可拖动进度条定位）";
            }
            UpdateMediaButtonLabels();
            return;
        }
        if (_pvwScene.IsAudioScene && _activeAudioScene?.Id == _pvwScene.Id &&
            (_audioPlayback.HasPlayer || _audioPlayback.IsLoading))
        {
            var wasPlaying = _audioPlayback.IsPlaying;
            _audioPlayback.TogglePause();
            StatusText.Text = wasPlaying ? $"音频暂停：{_pvwScene.Name}" : $"音频继续：{_pvwScene.Name}";
            UpdateMediaButtonLabels();
            return;
        }
        if (_videoPlayers.TryGetValue(_pvwScene.Id, out var playback))
        {
            var wasPlaying = playback.State.IsPlaying;
            ToggleVideoPlayback(playback, _pvwScene.Name);
            StatusText.Text = wasPlaying ? $"视频暂停：{_pvwScene.Name}" : $"视频继续：{_pvwScene.Name}";
            UpdateMediaButtonLabels();
            return;
        }
        if (_pvwScene.IsMediaScene)
        {
            StartPvwPreview(_pvwScene, startPaused: false);
            StatusText.Text = $"PVW 预览播放：{_pvwScene.Name}";
            UpdateMediaButtonLabels();
            return;
        }
        StatusText.Text = $"“{_pvwScene.Name}”不是可播放的媒体节目。";
    }

    private void PvwStop_OnClick(object sender, RoutedEventArgs e)
    {
        if (_pvwScene is null) return;
        if (_pvwPreviewPlayer is not null)
        {
            var name = _pvwScene.Name;
            StopPvwPreview();
            _pvwSeekPosition = TimeSpan.Zero;
            PvwThumbnail.Visibility = Visibility.Collapsed;
            PvwPlaceholderText.Text = "预览已停止 · 按 ▶ 重新载入";
            PvwPlaceholderText.Visibility = Visibility.Visible;
            UpdatePvwProgressDisplay(TimeSpan.Zero, _pvwDuration);
            UpdateMediaButtonLabels();
            StatusText.Text = $"PVW 预览已停止：{name}";
            return;
        }
        if (_pvwScene.IsAudioScene && _activeAudioScene?.Id == _pvwScene.Id)
        {
            StopAudioPlayer();
            UpdatePgmPanel();
            StatusText.Text = $"音频已停止：{_pvwScene.Name}";
            UpdateMediaButtonLabels();
            return;
        }
        if (_videoPlayers.TryGetValue(_pvwScene.Id, out var playback))
        {
            StopAndRemoveVideo(_pvwScene.Id, playback);
            if (_activeVisualScene?.Id == _pvwScene.Id)
            {
                ClearManualNextFor(_pvwScene);
                _activeVisualScene = null;
                ShowSafeBackground();
            }
            UpdatePgmPanel();
            StatusText.Text = $"视频已停止：{_pvwScene.Name}";
            UpdateMediaButtonLabels();
            return;
        }
        StatusText.Text = $"“{_pvwScene.Name}”当前没有可停止的播放。";
    }

    private void PvwRewind_OnClick(object sender, RoutedEventArgs e)
    {
        if (_pvwScene is null) return;
        if (_pvwPreviewPlayer is not null)
        {
            SeekPvwPreview(TimeSpan.Zero);
            StatusText.Text = $"PVW 已回到起点并定格：{_pvwScene.Name}";
            return;
        }
        if (_pvwScene.IsAudioScene && _activeAudioScene?.Id == _pvwScene.Id &&
            (_audioPlayback.HasPlayer || _audioPlayback.IsLoading))
        {
            _audioPlayback.Seek(TimeSpan.Zero);
            StatusText.Text = $"音频已回到起点：{_pvwScene.Name}";
            UpdateMediaButtonLabels();
            return;
        }
        if (_videoPlayers.TryGetValue(_pvwScene.Id, out var playback))
        {
            SeekVideo(playback, TimeSpan.Zero);
            StatusText.Text = $"视频已回到初始帧：{_pvwScene.Name}";
            UpdateMediaButtonLabels();
            return;
        }
        if (_pvwScene.IsMediaScene)
        {
            _pvwSeekPosition = TimeSpan.Zero;
            UpdatePvwProgressDisplay(TimeSpan.Zero, _pvwDuration);
            StatusText.Text = $"“{_pvwScene.Name}”已复位；推入后将从头播放。";
            return;
        }
        StatusText.Text = $"“{_pvwScene.Name}”不是可播放的媒体节目。";
    }

    private void UpdateDashboard()
    {
        ClockText.Text = DateTime.Now.ToString("HH:mm:ss");
        var started = _isPresentationMode ? _presentationStartedAt
            : _isRehearsalMode ? _rehearsalStartedAt
            : null;
        ShowTimeText.Text = started is { } start ? FormatClock(DateTime.Now - start) : "00:00:00";
        _monitorTick++;
        if (_monitorTick % 2 == 0) _systemMonitor.Refresh();
        CpuText.Text = $"{_systemMonitor.CpuPercent}%";
        MemoryText.Text = $"{_systemMonitor.MemoryPercent}%";
        CpuText.Foreground = LoadBrush(_systemMonitor.CpuPercent);
        MemoryText.Foreground = LoadBrush(_systemMonitor.MemoryPercent);
        UpdateMediaProgress();
    }

    private static string FormatClock(TimeSpan value)
    {
        if (value < TimeSpan.Zero) value = TimeSpan.Zero;
        return $"{(int)value.TotalHours:00}:{value.Minutes:00}:{value.Seconds:00}";
    }

    private void UpdatePgmPanel()
    {
        var thumbnailSequence = ++_pgmThumbnailSequence;
        var visual = _activeVisualScene;
        UpdateMediaButtonLabels();
        PgmBlackoutOverlay.Visibility = _isBlackout && !_isPresentationMode
            ? Visibility.Visible
            : Visibility.Collapsed;
        if (visual is null || visual.SourceKind is not (SceneSourceKind.ExternalWindow or SceneSourceKind.Application))
            RehearsalPlaceholder.Visibility = Visibility.Collapsed;
        PgmPreviewAspect.AspectRatio = GetSceneAspectRatio(visual);
        PgmTitleText.Text = $"画面：{visual?.Name ?? "保底"} ｜ 音频：{_activeAudioScene?.Name ?? "无"}";
        UpdatePgmNextScenePanel();

        PgmStatusPanel.Visibility = Visibility.Visible;
        PgmThumbnailPanel.Visibility = _isPresentationMode ? Visibility.Visible : Visibility.Collapsed;
        PgmThumbnail.Source = null;
        PgmThumbnail.Visibility = Visibility.Collapsed;
        PgmThumbnailHint.Visibility = Visibility.Visible;

        if (_isBlackout)
        {
            PgmThumbnailHint.Text = "黑场";
            RefreshPgmInfo();
            RefreshOnAirFlags();
            return;
        }

        if (visual is null)
        {
            PgmThumbnailHint.Text = "保底";
            RefreshPgmInfo();
            RefreshOnAirFlags();
            return;
        }

        RefreshPgmInfo();
        RefreshOnAirFlags();

        if (visual.IsVideoScene)
        {
            if (visual.Thumbnail is not null)
            {
                PgmThumbnail.Source = visual.Thumbnail;
                PgmThumbnail.Visibility = Visibility.Visible;
                PgmThumbnailHint.Visibility = Visibility.Collapsed;
            }
            else if (_videoPlayers.ContainsKey(visual.Id))
            {
                PgmThumbnailHint.Text = "视频播放中";
            }
            else
            {
                _ = LoadThumbnailAsync(visual, thumbnailSequence, PgmThumbnail, PgmThumbnailHint, () => _pgmThumbnailSequence);
            }
        }
        else if (visual.SourceKind == SceneSourceKind.Image)
            ShowImageThumbnail(visual.Source, PgmThumbnail, PgmThumbnailHint);
        else
            PgmThumbnailHint.Text = $"{DescribeKind(visual)} · 仅显示信息";
    }

    private void UpdatePgmNextScenePanel()
    {
        var current = _activeVisualScene ?? _activeAudioScene ??
                      (_currentScene is { } fallback && _scenes.Contains(fallback) ? fallback : null);
        var next = current is null ? null : ResolveNextScene(current);
        var applicable = current is not null &&
                         current.SourceKind is not SceneSourceKind.ExternalWindow and not SceneSourceKind.Application &&
                         next is not null;

        PgmNextInfoPanel.Visibility = applicable ? Visibility.Visible : Visibility.Collapsed;
        PgmNextSceneEmpty.Visibility = applicable ? Visibility.Collapsed : Visibility.Visible;
        PgmNextSceneTitle.Visibility = applicable ? Visibility.Visible : Visibility.Collapsed;
        PgmNextSceneMeta.Visibility = applicable ? Visibility.Visible : Visibility.Collapsed;
        PgmNextSceneInfo.Visibility = applicable ? Visibility.Visible : Visibility.Collapsed;
        PgmNextThumbnail.Visibility = Visibility.Collapsed;
        PgmNextThumbnailHint.Visibility = Visibility.Visible;
        PgmNextThumbnail.Source = null;

        if (!applicable)
        {
            PgmNextSceneState.Text = "—";
            PgmNextSceneState.Foreground = LabelBrush;
            PgmNextThumbnailHint.Text = "图文简介";
            return;
        }

        var manual = HasManualNextScene(current!);
        PgmNextSceneState.Text = manual ? "手动设定" : "自动待播";
        PgmNextSceneState.Foreground = manual ? GreenBrush : LabelBrush;
        PgmNextSceneTitle.Text = $"{next!.IdLabel}  {next.Name}";

        PgmNextSceneMeta.Inlines.Clear();
        PgmNextSceneMeta.Inlines.Add(new Run(DescribeKind(next))
        {
            Foreground = KindBrush(next.SourceKind),
            FontWeight = FontWeights.SemiBold
        });
        PgmNextSceneMeta.Inlines.Add(new Run("  ·  ") { Foreground = LabelBrush });
        PgmNextSceneMeta.Inlines.Add(new Run(next.Shortcut) { Foreground = CyanBrush });
        PgmNextSceneMeta.Inlines.Add(new Run("  ·  ") { Foreground = LabelBrush });
        PgmNextSceneMeta.Inlines.Add(new Run(manual ? "手动待播" : "播放完成后自动推入") { Foreground = manual ? GreenBrush : YellowBrush });
        PgmNextSceneInfo.Text = Shorten(string.IsNullOrWhiteSpace(next.Description) ? DescribeScene(next) : next.Description, 160);

        if (next.SourceKind == SceneSourceKind.Image)
        {
            var bitmap = TryLoadBitmap(next.Source);
            if (bitmap is not null)
            {
                PgmNextThumbnail.Source = bitmap;
                PgmNextThumbnail.Visibility = Visibility.Visible;
                PgmNextThumbnailHint.Visibility = Visibility.Collapsed;
            }
            else
            {
                PgmNextThumbnailHint.Text = "图片无法加载";
            }
        }
        else if (next.Thumbnail is not null)
        {
            PgmNextThumbnail.Source = next.Thumbnail;
            PgmNextThumbnail.Visibility = Visibility.Visible;
            PgmNextThumbnailHint.Visibility = Visibility.Collapsed;
        }
        else
        {
            PgmNextThumbnailHint.Text = next.IsVideoScene ? "视频 · 图文简介" : $"{DescribeKind(next)} · 图文简介";
        }
    }

    private void RefreshOnAirFlags()
    {
        foreach (var scene in _scenes)
        {
            scene.IsOnAir =
                _activeVisualScene?.Id == scene.Id ||
                _activeAudioScene?.Id == scene.Id ||
                _textOverlayScene?.Id == scene.Id ||
                _pendingActivationScene?.Id == scene.Id;
        }
    }

    private void ShowSafeBackground()
    {
        RehearsalPlaceholder.Visibility = Visibility.Collapsed;
        UpdateBackgroundVisibility();
        HideTextOverlay();
    }

    private void ShowRehearsalPlaceholder(SceneDefinition scene)
    {
        RehearsalPlaceholderTitle.Text = scene.Name;
        RehearsalPlaceholderSource.Text = string.IsNullOrWhiteSpace(scene.Source)
            ? DescribeKind(scene)
            : $"{DescribeKind(scene)} · {Shorten(scene.Source, 80)}";
        RehearsalPlaceholder.Visibility = Visibility.Visible;
    }

    private void Blackout_OnClick(object sender, RoutedEventArgs e) => ToggleBlackout();

    private void ReturnFallback_OnClick(object sender, RoutedEventArgs e) => ReturnToDirector();

    private void ToggleToolbox()
    {
        if (!_isPresentationMode) return;
        PresentationToolboxPopup.IsOpen = !PresentationToolboxPopup.IsOpen;
        UpdatePresentationInputMode();
        if (PresentationToolboxPopup.IsOpen)
        {
            _overlayWindow?.Activate();
            PresentationOverlay.Focus();
        }
    }

    private void CloseToolbox_OnClick(object sender, RoutedEventArgs e)
    {
        PresentationToolboxPopup.IsOpen = false;
        UpdatePresentationInputMode();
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
            _overlayWindow?.Activate();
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
                PresentationToolboxPopup.IsOpen = false;
                PresentationOverlay.Visibility = Visibility.Collapsed;
                Topmost = true;
                Activate();
            }
            StopPvwPreview();
            StopAllInternalMedia();
            BlackoutOverlay.Visibility = _isPresentationMode ? Visibility.Visible : Visibility.Collapsed;
            PgmBlackoutOverlay.Visibility = _isPresentationMode ? Visibility.Collapsed : Visibility.Visible;
            UpdatePresentationInputMode();
            UpdatePgmPanel();
            StatusText.Text = $"黑场输出中 · {_appSettings.BlackoutShortcut} 或场景快捷键恢复";
            return;
        }

        _isBlackout = false;
        BlackoutOverlay.Visibility = Visibility.Collapsed;
        PgmBlackoutOverlay.Visibility = Visibility.Collapsed;
        if (_isPresentationMode)
            PresentationOverlay.Visibility = Visibility.Visible;
        UpdatePresentationInputMode();
        RestoreSceneAfterBlackout();
    }

    private async void ActivateScene(SceneDefinition scene, bool skipTransition = false)
    {
        var availability = SceneAvailabilityService.Evaluate(scene, _externalWindows);
        scene.IsMissing = availability.IsMissing;
        scene.MissingReason = availability.Reason;
        if (availability.IsMissing)
        {
            StatusText.Text = $"MISSING：{scene.Name} · {availability.Reason}";
            UpdatePgmPanel();
            return;
        }

        RehearsalPlaceholder.Visibility = Visibility.Collapsed;
        if (_pvwPreviewSceneId == scene.Id)
        {
            if (_pendingStartPosition is null && scene.IsMediaScene)
            {
                var cue = _pvwPreviewPlayer is not null
                    ? _pvwSeekPosition ?? TimeSpan.FromMilliseconds(Math.Max(0, _pvwPreviewState.TimeMs))
                    : _pvwSeekPosition ?? TimeSpan.Zero;
                SetPendingStartPosition(scene, cue);
            }
            StopPvwPreview();
        }
        var wasBlackout = _isBlackout;
        var sequence = ++_activationSequence;
        var isAudioScene = IsAudioScene(scene);
        var visualSequence = isAudioScene ? _visualSequence : ++_visualSequence;
        var previousVisualScene = _activeVisualScene ?? _sceneHiddenForTransition;
        if (_manualNextSceneOwnerId is not null &&
            !string.Equals(_manualNextSceneOwnerId, scene.Id, StringComparison.OrdinalIgnoreCase))
        {
            _manualNextScene = null;
            _manualNextSceneOwnerId = null;
        }
        _currentScene = scene;
        _pendingActivationScene = scene;
        _isBlackout = false;
        BlackoutOverlay.Visibility = Visibility.Collapsed;
        PresentationSceneTitle.Text = scene.Name;
        StatusText.Text = $"已调度：{scene.Name} · {scene.Shortcut}";

        if (scene.SourceKind == SceneSourceKind.Text && scene.TextOverlay)
        {
            if (wasBlackout && _activeVisualScene is { } blackoutVisual)
            {
                _sceneHiddenForTransition = null;
                ActivateScene(blackoutVisual, skipTransition: true);
                _ = Dispatcher.BeginInvoke(new Action(() => ActivateScene(scene, skipTransition: true)));
                return;
            }
            ShowTextScene(scene, overlay: true);
            _textOverlayScene = scene;
            UpdatePgmPanel();
            ShowSceneTitle(scene, sequence);
            StatusText.Text = $"叠加文字：{scene.Name} · {scene.Shortcut}";
            _pendingActivationScene = null;
            FollowNextScene(scene);
            return;
        }

        if (IsAudioScene(scene))
        {
            if (wasBlackout && _activeVisualScene is { } visualScene)
            {
                _sceneHiddenForTransition = null;
                ActivateScene(visualScene, skipTransition: true);
                _ = Dispatcher.BeginInvoke(new Action(() => ActivateScene(scene, skipTransition: true)));
                return;
            }
            if (_sceneHiddenForTransition is { } pendingVisual)
            {
                _sceneHiddenForTransition = null;
                ActivateScene(pendingVisual, skipTransition: true);
                _ = Dispatcher.BeginInvoke(new Action(() => ActivateScene(scene, skipTransition: true)));
                return;
            }
            PlayAudioScene(scene);
            ShowSceneTitle(scene, sequence);
            UpdatePgmPanel();
            _pendingActivationScene = null;
            FollowNextScene(scene);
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
                if (sequence != _activationSequence || _isBlackout)
                {
                    _pendingActivationScene = null;
                    return;
                }
                _sceneHiddenForTransition = null;
            }
        }
        if (sequence != _activationSequence || _isBlackout)
        {
            _pendingActivationScene = null;
            return;
        }

        _activeVisualScene = scene;
        SetPresentationOutputForScene(scene);
        RehearsalPlaceholder.Visibility = Visibility.Collapsed;
        switch (scene.SourceKind)
        {
            case SceneSourceKind.ExternalWindow:
                if (_isRehearsalMode)
                {
                    ShowRehearsalPlaceholder(scene);
                    StatusText.Text = $"彩排占位：{scene.Name} · 正式演播时才会激活外部窗口";
                }
                else
                {
                    var activated = _externalWindows.TryActivate(scene.Source, scene.ExternalWindowProcessName,
                        _appSettings.PresentationMonitorDeviceName);
                    if (_overlayWindow is not null) FullscreenWindowService.BringToTop(_overlayWindow);
                    StatusText.Text = activated
                        ? $"已激活外部窗口：{scene.Source} · {scene.Shortcut}"
                        : $"未找到外部窗口：{scene.Source} · 可重新选择窗口或使用标题关键词";
                }
                break;
            case SceneSourceKind.Application:
                ShowRehearsalPlaceholder(scene);
                StatusText.Text = _isRehearsalMode
                    ? $"彩排占位：{scene.Name} · 正式演播时才会激活应用窗口"
                    : $"应用窗口节目：{scene.Name} · 请确认目标窗口已打开";
                break;
            case SceneSourceKind.LocalMedia:
                ShowVideoScene(scene);
                break;
            case SceneSourceKind.Image:
                ShowSceneImage(scene.Source);
                break;
            case SceneSourceKind.Text:
                ShowTextScene(scene, overlay: false);
                break;
            case SceneSourceKind.Url:
                await NavigateToUrl(scene, visualSequence);
                break;
        }
        if (sequence != _activationSequence || _isBlackout)
        {
            _pendingActivationScene = null;
            return;
        }
        ShowSceneTitle(scene, sequence);
        UpdatePgmPanel();
        _pendingActivationScene = null;
        FollowNextScene(scene);
    }

    private void SetPresentationOutputForScene(SceneDefinition? scene)
    {
        if (!_isPresentationMode || _presentationWindow is null) return;
        var isExternalWindow = scene?.SourceKind == SceneSourceKind.ExternalWindow;
        _presentationWindow.OutputAspect.AspectRatio = GetSceneAspectRatio(scene);
        _presentationWindow.OutputBackground.Background = isExternalWindow
            ? System.Windows.Media.Brushes.Transparent
            : System.Windows.Media.Brushes.Black;
        _presentationWindow.Topmost = true;
        if (_overlayWindow is not null) FullscreenWindowService.BringToTop(_overlayWindow);
        MediaFrame.Visibility = isExternalWindow ? Visibility.Collapsed : Visibility.Visible;
        UpdatePresentationInputMode();
        UpdatePgmPanel();
    }

    private void UpdatePresentationInputMode()
    {
        if (_presentationWindow is null) return;
        var isExternalWindow = _activeVisualScene?.SourceKind == SceneSourceKind.ExternalWindow;
        FullscreenWindowService.SetClickThrough(_presentationWindow, isExternalWindow && !_markerEnabled && !_isBlackout);
        if (_overlayWindow is not null)
        {
            // 覆盖窗口只在需要交互时接收鼠标：记号笔、工具箱或黑场备用按钮。
            FullscreenWindowService.SetClickThrough(_overlayWindow,
                !(_markerEnabled || PresentationToolboxPopup.IsOpen || _isBlackout));
        }
    }

    private async void ShowSceneTitle(SceneDefinition scene, int sequence)
    {
        if (sequence != _activationSequence || _isBlackout) return;
        if (!_appSettings.ShowSceneTitle)
        {
            TitleOverlay.Visibility = Visibility.Collapsed;
            PresentationTitleOverlay.Visibility = Visibility.Collapsed;
            return;
        }
        OverlayText.Text = scene.Name;
        OverlayText.Foreground = System.Windows.Media.Brushes.White;
        PresentationTitleText.Text = scene.Name;
        TitleOverlay.Visibility = Visibility.Visible;
        PresentationTitleOverlay.Visibility = Visibility.Visible;
        await Task.Delay(TimeSpan.FromSeconds(Math.Clamp(_appSettings.SceneTitleSeconds, 1, 30)));
        if (sequence == _activationSequence && OverlayText.Text == scene.Name)
        {
            TitleOverlay.Visibility = Visibility.Collapsed;
            PresentationTitleOverlay.Visibility = Visibility.Collapsed;
        }
    }

    private static bool IsAudioScene(SceneDefinition scene) =>
        scene.SourceKind == SceneSourceKind.LocalMedia && IsAudioFile(scene.Source);

    private static bool IsAudioFile(string source) =>
        new[] { ".mp3", ".wav", ".aac", ".m4a", ".wma", ".flac" }
            .Contains(Path.GetExtension(source).ToLowerInvariant());

    private static bool IsVideoScene(SceneDefinition scene) =>
        scene.SourceKind == SceneSourceKind.LocalMedia && !IsAudioFile(scene.Source);

    private void PlayAudioScene(SceneDefinition scene, bool fromChain = false)
    {
        if (!fromChain)
        {
            _audioChainVisited.Clear();
            _audioChainVisited.Add(scene.Id);
        }
        if (_activeAudioScene?.Id == scene.Id && _audioPlayback.CurrentSceneId == scene.Id)
        {
            _audioPlayback.SetVolume(scene.Volume);
            if (TakePendingStartPosition(scene) is { } resume)
                _audioPlayback.Seek(resume);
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
            var pendingStart = TakePendingStartPosition(scene);
            _activeAudioScene = scene;
            _currentScene = scene;
            _audioPlayback.Play(scene.Id, path, scene.Volume, pendingStart);
            StatusText.Text = $"音频正在载入：{path}";
        }
        catch (Exception ex)
        {
            StatusText.Text = $"媒体文件打开失败：{ex.Message}";
        }
    }

    private void AudioPlayback_OnEnded(object? sender, string sceneId)
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (_activeAudioScene?.Id != sceneId) return;
            HandleAudioEnded(_activeAudioScene);
        }));
    }

    private void AudioPlayback_OnFailed(object? sender, AudioPlaybackFailure failure)
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (_activeAudioScene?.Id != failure.SceneId) return;
            ReportMediaFailure("音频", failure.Source);
            StopAudioPlayer();
        }));
    }

    private void AudioPlayback_OnSnapshotChanged(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            UpdateMediaButtonLabels();
            if (_activeAudioScene is null) return;
            if (_audioPlayback.IsLoading)
                StatusText.Text = $"音频正在载入：{_activeAudioScene.Source}";
            else if (_audioPlayback.HasPlayer && _audioPlayback.IsPlaying &&
                     StatusText.Text.StartsWith("音频正在载入", StringComparison.Ordinal))
                StatusText.Text = $"音频播放中：{_activeAudioScene.Source}";
        }));
    }

    private void HandleAudioEnded(SceneDefinition scene)
    {
        if (_activeAudioScene?.Id != scene.Id) return;
        var next = ResolveNextScene(scene);
        if ((scene.AutoAdvance || HasManualNextScene(scene)) &&
            next is { IsAudioScene: true } && _audioChainVisited.Add(next.Id))
        {
            StatusText.Text = $"音频结束，自动推入：{next.Name}";
            PlayAudioScene(next, fromChain: true);
            if (_activeAudioScene?.Id == next.Id)
            {
                _currentScene = next;
                PresentationSceneTitle.Text = next.Name;
                ShowSceneTitle(next, _activationSequence);
            }
            UpdatePgmPanel();
            FollowNextScene(next);
            return;
        }
        StopAudioPlayer();
        ClearManualNextFor(scene);
        UpdatePgmPanel();
        StatusText.Text = $"音频播放结束：{scene.Name}";
    }

    private async void ShowVideoScene(SceneDefinition scene)
    {
        MediaLogService.Write($"视频请求：{scene.Id} {scene.Source} active={_activeVisualScene?.Id ?? "null"}");
        if (_activeVisualScene?.Id != scene.Id)
        {
            MediaLogService.Write($"视频请求已丢弃：{scene.Id}，当前 active={_activeVisualScene?.Id ?? "null"}");
            return;
        }
        try
        {
            var pendingStart = TakePendingStartPosition(scene);
            // 缩略图解码可能正在占用 VLC 资源；正式推入前先取消，避免同时创建多个播放器。
            _thumbnailService.CancelPendingCaptures();
            var path = Path.GetFullPath(scene.Source);
            if (!File.Exists(path))
            {
                StatusText.Text = $"找不到视频文件：{path}";
                UpdatePgmPanel();
                return;
            }

            VideoPlayback playback;
            if (_videoPlayers.TryGetValue(scene.Id, out var cachedPlayer))
            {
                playback = cachedPlayer;
            }
            else
            {
                MediaLogService.Write($"视频播放器创建开始：{path}");
                var player = await Task.Run(() => new MediaPlayer(_libVlc));
                MediaLogService.Write($"视频播放器创建完成：{path}");
                if (_activeVisualScene?.Id != scene.Id)
                {
                    _ = MediaPlayerRelease.Release(player, $"过期视频预创建 · {scene.Id}");
                    return;
                }
                var view = new VideoView
                {
                    Visibility = Visibility.Collapsed,
                    HorizontalContentAlignment = WpfHorizontalAlignment.Stretch,
                    VerticalContentAlignment = WpfVerticalAlignment.Stretch
                };
                view.MediaPlayer = player;
                player.EncounteredError += (_, _) => Dispatcher.BeginInvoke(new Action(() =>
                    ReportMediaFailure("视频", path)));
                player.EndReached += (_, _) => Dispatcher.BeginInvoke(new Action(() => HandleVideoEnded(scene)));
                var pendingApplied = false;
                player.Playing += (_, _) =>
                {
                    if (pendingApplied || pendingStart is null) return;
                    pendingApplied = true;
                    var target = Math.Max(0, (long)pendingStart.Value.TotalMilliseconds);
                    _ = Task.Run(() =>
                    {
                        try
                        {
                            player.Time = target;
                            MediaLogService.Write($"视频从 PVW 定格续播：{scene.Name} {pendingStart.Value}");
                        }
                        catch (Exception ex)
                        {
                            MediaLogService.Write($"视频续播定位失败：{ex.GetType().Name}: {ex.Message}");
                        }
                    });
                };
                playback = new VideoPlayback(player, view);
                _videoPlayers[scene.Id] = playback;
                VideoPlayerHost.Children.Add(view);
                MediaLogService.Write($"视频视图已加入：{path}");
            }

            if (_activeVisualScene?.Id != scene.Id)
            {
                if (_videoPlayers.TryGetValue(scene.Id, out var current) && ReferenceEquals(current, playback))
                    StopAndRemoveVideo(scene.Id, playback);
                return;
            }
            playback.View.Visibility = Visibility.Visible;
            var playerToPlay = playback.Player;
            var volume = ToVlcVolume(scene.Volume);
            var resume = pendingStart is { } start ? Math.Max(0, (long)start.TotalMilliseconds) : -1;
            var started = await Task.Run(() =>
            {
                try
                {
                    playerToPlay.Volume = volume;
                    if (playerToPlay.IsPlaying)
                    {
                        if (resume >= 0) playerToPlay.Time = resume;
                        return true;
                    }
                    // Play() 不会自动知道要播放哪个文件。旧版在这里调用
                    // player.Play(new Media(...))，v261210A 异步化时漏掉了媒体对象，
                    // 导致 PGM 没有画面、进度条不动。缓存播放器重播同样需要重新绑定。
                    using var media = new Media(_libVlc, path, FromType.FromPath);
                    AudioOutputCatalog.ConfigureMedia(media, _appSettings, $"PGM视频 · {scene.Id}");
                    MediaLogService.Write($"视频媒体绑定：{path}");
                    if (!playerToPlay.Play(media))
                        return false;
                    if (resume >= 0) playerToPlay.Time = resume;
                    return true;
                }
                catch (Exception ex)
                {
                    MediaLogService.Write($"视频启动失败：{ex.GetType().Name}: {ex.Message}");
                    return false;
                }
            });
            MediaLogService.Write($"视频 Play 返回：{scene.Source} started={started}");
            if (_activeVisualScene?.Id != scene.Id)
                return;
            if (!started)
            {
                ReportMediaFailure("视频", scene.Source);
                StopAndRemoveVideo(scene.Id, playback);
                ShowSafeBackground();
                // 即使视频未能解码，也保留当前节目在 PGM 的信息，让 NEXT 区域仍能提示
                // 用户设定的下一条节目；否则会错误地显示“暂无下一节目”。
                UpdatePgmPanel();
                return;
            }
            SafeBackgroundText.Visibility = Visibility.Collapsed;
            MediaLogService.Write($"视频开始：{scene.Source} · 输出={AudioOutputCatalog.Describe(_appSettings)} · " +
                                  $"volume={volume} state=playing");
            StatusText.Text = $"视频播放中：{scene.Source}";
        }
        catch (Exception ex)
        {
            StatusText.Text = $"视频文件打开失败：{ex.Message}";
            MediaLogService.Write($"视频文件打开失败：{scene.Id} {ex.GetType().Name}: {ex.Message}");
            UpdatePgmPanel();
        }
    }

    private void HandleVideoEnded(SceneDefinition scene)
    {
        if (_activeVisualScene?.Id != scene.Id) return;
        var next = ResolveNextScene(scene);
        if ((scene.AutoAdvance || HasManualNextScene(scene)) &&
            next is { IsAudioScene: false })
        {
            StatusText.Text = $"视频结束，自动推入：{next.Name}";
            ActivateScene(next, skipTransition: true);
            return;
        }
        if (_videoPlayers.TryGetValue(scene.Id, out var playback))
            playback.View.Visibility = Visibility.Collapsed;
        ClearManualNextFor(scene);
        _activeVisualScene = null;
        ShowSafeBackground();
        UpdatePgmPanel();
        StatusText.Text = $"视频播放结束：{scene.Name} · 已切回保底画面";
    }

    private void ReportMediaFailure(string mediaType, string source)
    {
        MediaLogService.Write($"{mediaType}播放失败：{source}；音频输出={AudioOutputCatalog.Describe(_appSettings)}");
        StatusText.Text = $"{mediaType}解码或播放失败：{source}；请检查文件编码、音频输出设备或 VLC 运行库。" +
                          " 若同时打开了 PowerPoint，它可能独占音频设备，请退出 PPT 或在“演示设置 → 音频输出”换一个设备。";
    }

    private static int ToVlcVolume(double volume) => (int)Math.Round(Math.Clamp(volume, 0, 1) * 100);

    private void DeactivateVisual(SceneDefinition? scene)
    {
        if (scene is null) return;

        if (IsVideoScene(scene) && _videoPlayers.TryGetValue(scene.Id, out var player))
        {
            player.View.Visibility = Visibility.Collapsed;
            if (scene.ContinueVideoOnSceneSwitch)
            {
                var mediaPlayer = player.Player;
                var volume = scene.VideoAudioToBus ? ToVlcVolume(scene.Volume) : 0;
                _ = Task.Run(() => { try { mediaPlayer.Volume = volume; } catch { } });
            }
            else
                StopAndRemoveVideo(scene.Id, player);
        }

        ImageSurface.Visibility = Visibility.Collapsed;
        HideTextOverlay();
        if (WebSurface.CoreWebView2 is not null) WebSurface.CoreWebView2.Stop();
        WebSurface.Visibility = Visibility.Collapsed;
        _activeVisualScene = null;
        UpdateBackgroundVisibility();
    }

    private void StopAndRemoveVideo(string sceneId, VideoPlayback playback)
    {
        playback.View.MediaPlayer = null;
        if (VideoPlayerHost.Children.Contains(playback.View))
            VideoPlayerHost.Children.Remove(playback.View);
        if (_videoPlayers.TryGetValue(sceneId, out var current) && ReferenceEquals(current, playback))
            _videoPlayers.Remove(sceneId);
        var player = playback.Player;
        _ = MediaPlayerRelease.Release(player, $"PGM视频 · {sceneId}");
    }

    private void StopAudioPlayer()
    {
        _audioPlayback.Stop();
        _activeAudioScene = null;
    }

    private void StopAllInternalMedia()
    {
        ++_activationSequence;
        ++_visualSequence;
        _pendingActivationScene = null;
        if (_sceneHiddenForTransition is not null)
            _activeVisualScene = _sceneHiddenForTransition;
        _sceneHiddenForTransition = null;
        StopAudioPlayer();
        foreach (var entry in _videoPlayers.ToArray()) StopAndRemoveVideo(entry.Key, entry.Value);
        ImageSurface.Visibility = Visibility.Collapsed;
        HideTextOverlay(clearScene: false);
        WebSurface.Visibility = Visibility.Collapsed;
        if (WebSurface.CoreWebView2 is not null) WebSurface.CoreWebView2.Stop();
        UpdateBackgroundVisibility();
    }

    private void ClearRuntimeProgramState()
    {
        _activeVisualScene = null;
        _activeAudioScene = null;
        _currentScene = null;
        _textOverlayScene = null;
        _sceneHiddenForTransition = null;
        _pendingActivationScene = null;
        _manualNextScene = null;
        _manualNextSceneOwnerId = null;
        _pendingStartSceneId = null;
        _pendingStartPosition = null;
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
        if (_textOverlayScene is { } overlayText) ShowTextScene(overlayText, overlay: true);
        UpdatePgmPanel();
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

    private void ShowTextScene(SceneDefinition scene, bool overlay)
    {
        var color = ParseColor(scene.TextColor, System.Windows.Media.Colors.White);
        ApplyTextOverlay(TextOverlayHost, TextSurface, TextMarkdownViewer, scene, overlay, color);
        ApplyTextOverlay(PresentationTextHost, PresentationTextSurface, PresentationTextMarkdown, scene, overlay, color);
        SafeBackgroundText.Visibility = Visibility.Collapsed;
    }

    private static void ApplyTextOverlay(Border host, TextBlock surface,
        System.Windows.Controls.FlowDocumentScrollViewer viewer, SceneDefinition scene, bool overlay,
        System.Windows.Media.Color color)
    {
        host.Visibility = Visibility.Visible;
        host.Background = overlay
            ? System.Windows.Media.Brushes.Transparent
            : new SolidColorBrush(System.Windows.Media.Color.FromRgb(5, 8, 12));
        host.VerticalAlignment = overlay ? VerticalAlignment.Bottom : VerticalAlignment.Center;
        host.Margin = overlay ? new Thickness(60, 0, 60, 56) : new Thickness(0);
        surface.TextAlignment = TextAlignment.Center;

        if (scene.TextMarkdown)
        {
            viewer.Document = MarkdownRenderer.Create(scene.Source, color, scene.TextFontSize);
            viewer.Visibility = Visibility.Visible;
            surface.Visibility = Visibility.Collapsed;
        }
        else
        {
            surface.Text = scene.Source;
            surface.Foreground = new SolidColorBrush(color);
            surface.FontSize = scene.TextFontSize;
            surface.Visibility = Visibility.Visible;
            viewer.Visibility = Visibility.Collapsed;
        }
    }

    private void HideTextOverlay(bool clearScene = true)
    {
        TextOverlayHost.Visibility = Visibility.Collapsed;
        TextSurface.Visibility = Visibility.Collapsed;
        TextMarkdownViewer.Visibility = Visibility.Collapsed;
        PresentationTextHost.Visibility = Visibility.Collapsed;
        PresentationTextSurface.Visibility = Visibility.Collapsed;
        PresentationTextMarkdown.Visibility = Visibility.Collapsed;
        if (clearScene) _textOverlayScene = null;
    }

    private static System.Windows.Media.Color ParseColor(string? text, System.Windows.Media.Color fallback)
    {
        if (string.IsNullOrWhiteSpace(text)) return fallback;
        try
        {
            if (System.Windows.Media.ColorConverter.ConvertFromString(text.Trim()) is System.Windows.Media.Color color)
                return color;
        }
        catch (FormatException) { }
        catch (NotSupportedException) { }
        return fallback;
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
            var core = WebSurface.CoreWebView2;
            if (core is null)
            {
                StatusText.Text = "网页控件尚未初始化完成，请稍后重试。";
                return;
            }
            if (!_webViewNewWindowHooked)
            {
                _webViewNewWindowHooked = true;
                core.NewWindowRequested += (_, e) =>
                {
                    e.Handled = true;
                    if (Uri.TryCreate(e.Uri, UriKind.Absolute, out var target) &&
                        target.Scheme is "http" or "https")
                    {
                        MediaLogService.Write($"网页新窗口已接管：{target}");
                        core.Navigate(target.ToString());
                    }
                    else
                    {
                        MediaLogService.Write($"网页新窗口已忽略：{e.Uri}");
                    }
                };
            }
            if (visualSequence != _visualSequence || _isBlackout) return;
            WebSurface.Visibility = Visibility.Visible;
            SafeBackgroundText.Visibility = Visibility.Collapsed;
            core.Navigate(uri.ToString());
            StatusText.Text = $"加载网页：{uri}";
        }
        catch (Exception ex)
        {
            StatusText.Text = $"网页加载失败：{ex.Message}；请确认已安装 WebView2 Runtime";
        }
    }
}
