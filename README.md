# 场景导播台 / SceneDirector

面向演讲、教学与演播的 Windows 多媒体场景切换平台。

> 一个按键，调度一个完整展示场景。

**天琴工作室（Lyra Studio）出品 / 海舟（Lyrazhou）制作**

当前版本：`v261203A`

版本号规则：`v + YYMMDD + 当日版本序号`，当日序号使用 `A、B、C、D...` 递增。例如同一天的第二个构建版本为 `v261130B`。

## 当前状态

这是可运行的 Windows WPF 预览版，已包含：

- C# / .NET 8 WPF Windows 桌面项目
- 场景键列表与场景预览工作区
- 按配置组合键注册全局快捷键，默认 `Ctrl + Shift + F1 ~ F12`
- 常驻保底背景图片及场景标题提示
- GitHub Actions Windows 构建与自包含发布配置
- 本机 JSON 场景配置加载与保存
- 基于 LibVLCSharp 的本地视频播放、后台音频播放和 URL 网页场景基础支持；Windows VLC 原生运行库随包发布
- 图片与文本场景、常驻保底背景和可设定转场时长（0–30 秒，精确到 0.1 秒）
- 全屏覆盖任务栏、可配置黑场与返回快捷键、按钮快捷键悬停提示
- 全屏使用无边框、不可调整尺寸的窗口；工具栏默认由 `Ctrl + Shift + T` 呼出
- 聚光灯默认 `Ctrl + Shift + L`：输出画面整体调暗，按住鼠标左键时显示跟随光标的圆形亮区，半径与调暗比例可设置；记号笔默认 `Ctrl + Shift + M`：左键临时标记、右键永久标记，颜色、粗细和临时标记停留时间可设置；清除标记默认 `Ctrl + Shift + C`；截屏默认 `Ctrl + Shift + S`，输出文件夹可设置
- 快捷键设置使用实际按键捕获，不再要求手动输入 `CTRL` 等文本；保存时会尝试注册全部全局热键，被其他程序占用时拒绝保存并提示具体按键
- 每场景音量、音乐续播，以及隐藏视频缓存续播与 BUS 音频开关
- 可见窗口选择器（含 Chrome 等窗口）和标题关键词匹配兜底
- Profile 保存场景与完整活动设置，兼容早期 Profile
- 音视频播放失败会在状态栏显示解码、输出设备或 VLC 运行库诊断提示
- 快捷键优先的场景列表、右键编辑、创建快捷键和确认删除
- 修复热键刷新时错误释放主窗口句柄引发的编辑保存崩溃
- 全屏演示工具箱：遮罩式聚光灯、双键记号笔（临时/永久）与按目标显示器截图
- 未处理异常尽力写入本机 `%AppData%\\SceneDirector\\crash-logs`，日志不上传网络

当前版本已完成阶段二媒体引擎升级、阶段三多显示器与外部窗口调度，以及阶段四前三项工具；录屏系统音频、正式安装包仍在后续收尾阶段。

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
- 本应用只在负责播放或渲染内置资源时占用对应资源；音视频由随包发布的 LibVLC 引擎负责解码。
- 常驻底图始终位于展示层底部，避免切换时出现黑场。
- 场景快捷键默认优先选择低冲突的 `Ctrl + Shift + F1 ~ F12`；黑场默认 `Ctrl + Shift + B`，返回导播台默认 `Ctrl + OEM_3`（反引号键），均可修改。

## 目录

```text
SceneDirector/
├── Models/                 # 场景定义
├── Services/               # 全局快捷键等基础服务
├── MainWindow.xaml         # 导播台主界面
├── MainWindow.xaml.cs      # 主界面逻辑
└── .github/workflows/      # Windows 自动构建
```
