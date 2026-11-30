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

阶段二/三交界版本加入可配置保底图转场时长（0.1 秒精度）、应用级黑场与返回快捷键、视频场景级续播播放器缓存及隐藏时音频 BUS 控制。续播视频隐藏时仍推进媒体进度；BUS 关闭时将其音量门控为 0，显示时恢复场景音量。Profile 序列化完整 AppSettings 与 SceneDefinition，并兼容仅含旧 SafeBackground 字段的历史文件。

外部窗口选择器使用 Win32 枚举用户可见顶层窗口，过滤工具窗口和 SceneDirector 自身，展示标题与进程名；激活时优先按标题和进程名匹配，若进程已变化则回退到标题关键词。黑场及返回导播台全局快捷键均可配置，启动注册失败时在状态栏报告占用组合。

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
