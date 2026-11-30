# 场景导播台 / SceneDirector

面向演讲、教学与演播的 Windows 多媒体场景切换平台。

> 一个按键，调度一个完整展示场景。

**天琴工作室（Lyra Studio）出品 / 海舟（Lyrazhou）制作**

当前版本：`v261130J`

版本号规则：`v + YYMMDD + 当日版本序号`，当日序号使用 `A、B、C、D...` 递增。例如同一天的第二个构建版本为 `v261130B`。

## 当前状态

这是第一版可运行工程骨架，已包含：

- C# / .NET 8 WPF Windows 桌面项目
- 场景键列表与场景预览工作区
- 按配置组合键注册全局快捷键，默认 `Ctrl + Shift + F1 ~ F12`
- 常驻底图 / 安全底图概念占位
- 5 秒标题提示占位
- GitHub Actions Windows 构建与自包含发布配置
- 本机 JSON 场景配置加载与保存
- 本地视频播放、后台音频播放和 URL 网页场景基础支持
- 图片与文本场景、常驻保底背景设置
- 全屏覆盖任务栏、Ctrl+Esc 黑场、每场景音量及音乐续播设置
- 快捷键优先的场景列表、右键编辑、创建快捷键和确认删除
- 修复热键刷新时错误释放主窗口句柄引发的编辑保存崩溃

当前版本处于阶段二开发中；多显示器、常驻底图窗口、工具箱、录屏和安装包将在后续阶段完善。

## 构建

在 Windows 10/11 和 .NET 8 SDK 环境中运行：

```powershell
dotnet restore
dotnet build -c Release --arch x64
dotnet publish -c Release -r win-x64 --self-contained true -o artifacts/SceneDirector-win-x64
```

也可以推送到 GitHub，由 Actions 在 Windows Runner 上自动生成 `SceneDirector-win-x64` 构建产物。

## 设计原则

- 每个快捷键绑定的是完整“场景”，而不是固定媒体类型。
- 已打开的 PPT、网页和其他应用优先作为外部窗口调度，不复制到本应用内存。
- 本应用只在负责播放或渲染内置资源时占用对应资源。
- 常驻底图始终位于展示层底部，避免切换时出现黑场。
- 默认快捷键优先选择低冲突的 `Ctrl + Shift + F1 ~ F12`。

## 目录

```text
SceneDirector/
├── Models/                 # 场景定义
├── Services/               # 全局快捷键等基础服务
├── MainWindow.xaml         # 导播台主界面
├── MainWindow.xaml.cs      # 主界面逻辑
└── .github/workflows/      # Windows 自动构建
```
