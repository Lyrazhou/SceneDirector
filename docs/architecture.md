# 技术架构

## 技术选型

- UI：WPF / .NET 8
- 配置存储：SQLite（后续加入）
- 网页：WebView2
- 音视频：Windows Media Foundation 或稳定的本地媒体组件（后续评估）
- 截屏录屏：Windows Graphics Capture（后续加入）
- 窗口管理：Win32 user32 API
- 构建：GitHub Actions `windows-latest`

阶段二已加入本地音视频与 URL 展示基础：视频使用 WPF `MediaElement`，音频使用独立隐藏的 `MediaElement` 通道，网页使用 `Microsoft.Web.WebView2.Wpf`。外部媒体仍由场景源路径或 URL 引用，后续设置界面负责提供文件选择和 URL 编辑。

## 分层

```text
Presentation
  MainWindow / Settings / OverlayWindows
Application
  SceneDispatcher / ProfileService / ToolBoxService
Domain
  SceneDefinition / SceneSource / DisplayMode
Infrastructure
  GlobalHotkey / WindowManager / Media / Persistence / Capture
```

## 资源策略

外部窗口只保存进程、窗口句柄和匹配规则，不把外部应用内容复制到 SceneDirector 的渲染内存中。内置媒体由独立服务按需加载，非当前场景不预加载，视频优先走硬件解码。

常驻底图和工具覆盖层应尽量使用独立、轻量的透明窗口；只有在启用工具时创建标注层。
