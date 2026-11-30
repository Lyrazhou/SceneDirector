# 场景导播台 / SceneDirector

面向演讲、教学与演播的 Windows 多媒体场景切换平台。

> 一个按键，调度一个完整展示场景。

**天琴工作室（Lyra Studio）出品 / 海舟（Lyrazhou）制作**

当前版本：`v261130G`

版本号规则：`v + YYMMDD + 当日版本序号`，当日序号使用 `A、B、C、D...` 递增。例如同一天的第二个构建版本为 `v261130B`。

## 当前状态

这是第一版可运行工程骨架，已包含：

- C# / .NET 8 WPF Windows 桌面项目
- 场景键列表与场景预览工作区
- `Ctrl + Shift + F1 ~ F12` 全局快捷键基础注册
- 常驻底图 / 安全底图概念占位
- 5 秒标题提示占位
- GitHub Actions Windows 构建与自包含发布配置
- 本机 JSON 场景配置加载与保存
- 本地视频播放、后台音频播放和 URL 网页场景基础支持

当前示例场景用于验证产品交互模型；外部窗口调度、媒体播放、网页渲染、工具箱和完整编辑界面将在后续迭代中加入。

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
