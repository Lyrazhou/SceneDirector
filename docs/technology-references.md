# 技术资料

- WPF Multimedia Overview: https://learn.microsoft.com/en-us/dotnet/desktop/wpf/graphics-multimedia/multimedia-overview
  - WPF 的 MediaElement/MediaPlayer 依赖 Windows Media Player 10 支持的媒体类型。
- WPF MediaElement API: https://learn.microsoft.com/en-us/dotnet/api/system.windows.controls.mediaelement?view=windowsdesktop-10.0
- Windows Media Foundation supported formats: https://learn.microsoft.com/en-us/windows/win32/medfound/supported-media-formats-in-media-foundation
- LibVLCSharp WPF README: https://github.com/videolan/libvlcsharp/blob/3.x/src/LibVLCSharp.WPF/README.md
- LibVLCSharp getting started: https://github.com/videolan/libvlcsharp/blob/3.x/docs/getting_started.md
- VideoLAN.LibVLC.Windows package: https://www.nuget.org/packages/VideoLAN.LibVLC.Windows
- Windows N Media Feature Pack: https://support.microsoft.com/en-us/windows/experience/platform-variants/media-feature-pack-for-windows-n

当前实现使用 LibVLCSharp.WPF 3.10.2 与 VideoLAN.LibVLC.Windows 3.0.24。视频使用 VideoView，音频使用无界面的 MediaPlayer，播放错误通过 EncounteredError 显示到状态栏。
