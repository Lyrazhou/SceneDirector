# SceneDirector 第一阶段需求基线

## 产品定位

SceneDirector 是单机 Windows 场景导播台。管理员和使用者是同一个人，配置与运行都在本机完成，主要用于演讲、课堂、演播和投屏展示。

## 核心抽象

一个快捷键绑定一个完整展示场景。场景可以由以下对象组成：

- 内置媒体：本地视频、音频、图片、文字、URL；
- 外部窗口：已经打开的 PPT、浏览器、PDF 或其他应用窗口；
- 应用启动源：需要时启动的 Windows 应用程序；
- 常驻底图：切换过程中始终位于底层的会标或背景图片。

快捷键不与媒体类型绑定。例如 F1 可以是 PPT-A，F2 可以是 PPT-B，F3 可以是音乐，F4 可以是后台网页。

## 已确认的运行模式

- 主屏复制模式；
- 主屏 + 扩展屏模式；
- 外部窗口保持其独立进程和内存空间；
- 默认使用低冲突快捷键，同时允许用户确认后强制尝试注册冲突键；
- 标题在切换开始后默认显示 5 秒；
- 音频可独立于当前画面后台播放。

## 迭代顺序

1. 场景配置持久化与导入导出；
2. 多显示器输出和常驻底图窗口；
3. 外部窗口发现、恢复、移动和最大化；
4. 内置音视频与 URL 场景；
5. 聚光灯、记号笔、截屏；
6. 录屏和系统音频策略；
7. 安装包、版本发布和崩溃日志。

当前已实现外部窗口选择器与基础激活：设置时可从用户可见窗口列表选择（展示标题/进程名），保存标题与进程名；运行时优先按二者匹配并恢复/置前，失效时仍可使用标题关键词匹配。外部窗口会移动到所选展示屏并尝试最大化；不支持最大化的窗口仍由目标屏幕上的 SceneDirector 黑色输出层提供边界保护。

第一版运行界面支持左侧同时显示场景名称与快捷键，并可通过“全屏开始”进入盲操作演示模式。进入后管理界面由全屏输出层覆盖，已注册的全局快捷键继续有效；返回导播台默认使用可配置的 `Ctrl + OEM_3`（反引号键），不使用 `Esc`。

场景绑定关系可以导出为独立的 `.sdp` Profile 文件，也可以从 Profile 加载后继续修改，适合保存不同课程、演讲、演播或活动方案。Profile 表示一次活动的完整设置方案，包括场景/快捷键、全局快捷键、背景转场、各类开关与每场景音量/媒体参数；媒体文件本身保留路径引用，不复制进 Profile。

阶段二设置入口支持编辑当前场景的名称、快捷键、来源类型、媒体文件路径、URL 和描述；本地媒体可通过文件选择器添加，修改后会自动更新快捷键注册并保存本机配置。

快捷键是场景配置的主索引：列表优先显示快捷键；可右键场景编辑，或创建新快捷键并编辑其场景；删除快捷键会先要求确认。快捷键绑定使用配置的组合键注册，而不是依赖列表顺序。

快捷键服务更新绑定时只注销旧的 Win32 热键并保留主窗口的 `HwndSource`；保存失败显示错误信息，不允许异常直接导致应用退出。

## 阶段二收尾

- 可设置常驻保底图片及 0–30 秒转场时长，精确到 0.1 秒；0 秒直接切换。纯音频场景保留当前画面，续播视频切换硬切。
- 黑场默认 `Ctrl + Shift + B`、返回导播台默认 `Ctrl + OEM_3`（反引号键），两者均可编辑并持久化；注册失败时提示占用。黑场作为顶层输出遮罩，停止 SceneDirector 内部媒体。
- 每条本地音视频场景保存独立音量；音乐可选切场续播。视频续播默认关闭；开启后隐藏时仍继续播放，按 BUS 设置决定音频是否输出（BUS 默认打开），关闭 BUS 时隐藏视频静音、显示时恢复音量；未续播的视频切走即停止，再次调用从头播放。
- 带有快捷键的界面按钮在悬停时显示快捷键方案。
- 窗口选择器仅列出用户可见顶层窗口；Chrome 等窗口可选择，仍保留标题文本匹配兜底。

## 阶段四工具箱进展

- 聚光灯使用全屏遮罩挖空实现：整个输出画面按“背景调暗比例”（默认 75%）变暗，按住鼠标左键时以光标为中心显示正常亮度的圆形区域，半径默认 160 像素，可在设置中调整；通过全局鼠标轮询，光标位于主屏导播台时也能响应，鼠标离开输出画面时不显示亮区。
- 记号笔基于 Canvas 折线绘制：左键绘制临时标记，松开后按“临时标记停留时间”（默认 3 秒）自动消失；右键绘制永久标记，不会自动消失；左右键同时按下时当前线条升级为永久标记。画笔颜色和粗细可在设置中调整。
- 清除标记默认快捷键 `Ctrl + Shift + C`，可清除临时和永久标记；返回导播台或重新开始演示时自动清空。
- 截屏按设置的展示屏执行，PNG 保存到设置中的截屏文件夹（留空时使用用户图片目录下的 `SceneDirector`）；截图使用 Windows GDI 直接读取目标显示器像素，也适用于外部窗口展示。
- 全屏窗口使用无边框、不可调整尺寸的覆盖方式，不显示任务栏按钮；工具栏通过独立 Popup 和全局快捷键呼出，避免被外部 PPT 或浏览器窗口覆盖。外部窗口场景下输出层自动开启鼠标穿透，使点击直接落到外部应用；开启记号笔时恢复输入捕获。
- 工具栏默认快捷键为 `Ctrl + Shift + T`；聚光灯、记号笔、清除标记、截屏分别默认为 `Ctrl + Shift + L`、`Ctrl + Shift + M`、`Ctrl + Shift + C`、`Ctrl + Shift + S`。这些快捷键进入 Profile 并参与冲突校验。
- 点击“全屏开始”后，主屏保留导播台窗口，独立的无边框输出窗口覆盖所选展示屏；无有效扩展屏时输出窗口回退到当前可用屏幕。
- 快捷键设置框通过实际键盘组合捕获并自动格式化，必须包含 Ctrl、Alt 或 Windows 修饰键；保存时会重新注册全部全局热键，若被系统或其他程序占用则拒绝保存并提示。
- 录屏及系统音频仍作为下一项独立实现，需加入 Windows 捕获/编码策略和停止、文件命名、音频来源设置。

## v261203B 导播台增强

- 启动应用只加载节目单并预监第一条节目，不自动播放任何媒体；演出时长从点击“全屏开始”开始累计。
- 节目单左键仅切换 PVW，不触发 PGM；只有场景快捷键、节目条“推入”按钮或 `Ctrl + Enter` 才推入 PGM。当前 PVW 的音量、暂停/继续、停止、回起点可在 PVW 面板下方预调。
- 节目条显示节目 ID 与音量滑块，媒体节目条提供暂停、停止、回起点按钮；在播节目的操作直接影响输出，未播节目的操作作为预调。正在播出的节目不接受右键编辑；编辑其他节目不会停止当前演出。
- PGM 面板在导播台模式下显示实时画面；进入扩展屏演出后，视频只显示静态缩略图与节目信息，音频显示实时控制条，外部窗口、网页与文字只显示文字信息。
- 音频节目播放不改变当前画面；视频结束后自动切回保底图。每条音频或视频可设置“下一场景”，音频链只能指向音频，视频链只能指向非音频节目，避免两条链互相抢占。
- 文字节目支持独占全屏或叠加输出，支持 Markdown、颜色与字号；叠加文字可覆盖图片、保底图和视频画面。
- 节目标题固定为白色，并在演示设置中提供显示开关与显示秒数。
- 主控台顶部显示系统时钟、演出时长、CPU 与内存百分比；CPU/内存每 2 秒采样一次，降低对播放流畅度的影响。
- 新增独立透明覆盖窗口：标题、文字叠加、聚光灯、记号笔与工具箱 Popup 均位于输出窗口之上。LibVLCSharp 的 `VideoHwndHost` 与 WebView2 属于 HwndHost，会遮挡同窗口内的 WPF 元素，因此覆盖层必须使用独立置顶窗口；未使用记号笔、工具箱或黑场时覆盖窗口鼠标穿透，外部 PPT/浏览器仍可正常操作。

## v261204A 导播台专业化与 PVW 跟随

- PVW 面板标题栏新增“编辑”按钮；编辑对象为当前 PVW，不要求先选中节目单。正在 PGM 输出、转场、文字叠加或待激活的节目仍拒绝编辑。
- 顶部工具栏新增“清除所有”：二次确认后，先把当前节目与全局设置导出到 `%AppData%\SceneDirector\backups\profile-yyyyMMdd-HHmmss.sdp`，再清空节目和快捷键，保留保底图、显示器、演示设置等全局参数；演播进行中按钮禁用。配置存储允许空节目数组，重启后保持空白方案。
- 主窗口构造时设置 `WindowState=Maximized`，每次启动均最大化。
- 顶部系统时钟与演出时长使用红色 32 号数字；CPU、内存每 2 秒采样，按 70% 和 90% 阈值显示绿、橙、红。
- PGM/PVW 节目标题放大，节目信息使用多色富文本：类型、ID、快捷键、文件、时长、音量、文字模式、下一场景和描述分别着色；PGM 信息区补全描述。
- “全屏开始”改为红色渐变的“演播开始！”大按钮，进入演播后变为“演播结束！”；点击结束弹出二次确认，快捷键或输出窗口关闭返回时不确认。
- 手动推入带“下一场景”的节目后，PVW 自动选中并预监下一场景；视频/音频自动续播后，PVW 继续跟随再下一条。
- 编辑弹窗期间使用 `_editorOpen` 延迟 PVW 跟随；保存和删除前再次检查目标是否已在编辑期间进入 PGM、转场或文字叠加；删除节目时清理其他节目的失效下一场景引用。
- 界面重构为矢量图标、状态灯、分区背景和节目缩略图卡片：左侧节目单为蓝灰面板，PGM 暗红、PVW 暗琥珀；PGM/PVW 预览区缩小到 300/240 像素，参数信息右置，控制按钮下置。
- 节目缩略图：图片直接加载，视频通过 `VideoThumbnailService` 抽取首帧；缩略图只用于界面，不写入 Profile；清空或切换节目时通过序号取消旧异步回填。

## v261205A 画面比例修复

- 新增 `SceneAspectRatio` 与 `SceneDefinition.AspectRatio`：`16:9（默认）`、`4:3`、`9:16`、`1:1`、`按素材原始比例`；旧 Profile 缺少字段或包含未知枚举值时回退 16:9。
- 新增 `Controls/AspectRatioDecorator`：根据可用空间计算固定宽高比、居中的子内容区域。PGM/PVW 预览不再跟随父容器高度拉伸成竖屏。
- PGM 预览默认 16:9；PVW 预览同步；节目编辑器的“画面比例”选择会实时影响 PVW/PGM 预览和扩展屏正式输出。
- 正式输出窗口内部也使用比例容器：非显示器比例的内容居中显示，剩余区域为黑边；外部窗口场景使用透明背景，避免黑边遮挡真实应用。
- “按素材原始比例”从图片/视频缩略图的像素宽高获取比例；缩略图未就绪时先按 16:9，缩略图生成完成后刷新当前 PGM/PVW/正式输出比例。
- PGM/PVW 信息区显示当前画面比例；编辑器说明更新为“比例同时影响预览与正式输出，剩余区域为黑边”。


## v261206A 节目单选择与 PVW 水印修复

- 节目单左键选择改为显式命中处理：在 `PreviewMouseLeftButtonDown` 中通过 `ItemsControl.ContainerFromElement` 定位节目卡片，更新选中项并刷新 PVW；不再依赖 `ListBoxItem` 对子控件的隐式选择。
- 节目卡片内的音量条、推入/暂停/停止/回起点按钮仍保持原有操作，左键按下不会设置 `e.Handled`，避免阻断子控件事件。
- `SceneList_OnSelectionChanged` 改为读取新增项；`SelectPvwScene` 统一处理选中、滚动和 PVW 刷新，并在选中项未变化时兜底刷新 PVW。
- 右键菜单从 ListBox 级迁移到每个节目卡片，菜单点击通过 `ContextMenu.PlacementTarget.DataContext` 获取被右键的节目，避免总是编辑第一条；工具栏“编辑设置”在无选中项时回退到当前 PVW。
- PVW 右侧、“推入 PGM”按钮上方新增 `Viewbox + Path` 水印向上箭头，尺寸约 170×190 像素、浅色、透明度约 10%，`IsHitTestVisible=False`，不遮挡信息文字或按钮。

## v261207A 视频缩略图稳定性与导播台工作流

- 视频缩略图服务改为独立 LibVLC 实例，启动参数包含 `--vout=dummy`、`--intf=dummy`、`--no-audio`、`--no-spu`、`--avcodec-hw=none`；媒体额外设置 `:avcodec-hw=none`，保证无窗口解码与截图兼容。
- 缩略图任务使用单一 `SemaphoreSlim(1,1)` 串行执行，同一路径共享 `Task`，通过 `CancellationTokenSource` 取消；取消后由后台任务停止并释放 `MediaPlayer`，不在 VLC 回调线程内 `Sleep`，避免 UI 线程阻塞。
- 截图使用 `TaskCompletionSource` 等待 `TimeChanged >= 700ms` 后请求快照，最多等待 8 秒，并轮询临时文件落盘；成功、失败、超时、取消都会停止播放器并清理资源。
- 推入视频前调用 `CancelPendingCaptures()`；正在播放的视频不会启动缩略图截图；PGM 在扩展屏模式优先复用节目已缓存的缩略图，避免重复解码。
- `ShowVideoScene` 保持同一节目只创建一个 `VideoPlayback`；播放失败时回退到保底画面；`StopAndRemoveVideo` 安全移除 `VideoView`，避免重复停止或删除新播放器。
- PVW 标题栏“编辑 PVW 节目”按钮放大，并支持双击预览画面打开当前 PVW 编辑器。
- PGM、PVW、节目卡片控制按钮使用图标/箭头：`⏯`、`■`、`⏮`、`◀|`、`|▶`；视频支持 `NextFrame()` 前进一帧，后退一帧按 `Fps` 估算时间步长；音频节目不执行逐帧。
- 顶部工具栏放大并按配置、演出、工具、节目分组，分别使用青色、琥珀色、紫色、红色；节目卡片“推入 PGM”改为红色大按钮。
- PGM 区域改为左侧正式画面、中间向左 `NEXT` 大箭头、右侧只读“下一节目”图文简介；当前节目为外部窗口/应用程序或没有下一节目时显示空状态。
- PVW 最左侧新增朝上的红色大箭头按钮，点击调用 `PushPreviewToPgm()`；底部绿色“设为下一个节目”按钮只设置运行时下一节目，不立即推入。
- 运行时状态 `_manualNextScene` / `_manualNextSceneOwnerId` 优先于持久化 `NextSceneId`；覆盖已有下一节目时提示“当前播放节目已有设定下一节目，【标题】，是否强制覆盖？”。视频/音频结束或停止时清理对应运行时状态，避免误用于下一条节目。
- `Ctrl + Enter` 继续作为当前 PVW 强制推入 PGM 的默认全局快捷键；新按钮只复用同一推入入口，不注册新的冲突热键。

## v261207B 启动卡死修复

- 现象：v261207A 启动后无窗口，任务管理器可见 SceneDirector 进程但无响应。
- 根因：`VideoThumbnailService.GetThumbnailAsync()` 直接调用 async 的 `CaptureQueuedAsync()`；在首个未完成 await 之前，`MediaPlayer.Play()` 会在调用线程同步执行。启动时节目单选中、PVW 预监或批量缩略图都可能从 UI 线程进入该路径，导致 `MainWindow` 构造函数尚未返回、窗口无法显示。
- 修复：缩略图任务统一通过 `Task.Run(() => CaptureQueuedAsync(...))` 在线程池执行；缩略图专用 `LibVLC` 改为 `Lazy<LibVLC>`，首次截图时才初始化；批量缩略图从构造函数移到窗口 `Loaded` 事件之后启动。
- 新增 `%AppData%\SceneDirector\startup.log`，记录 `ctor:begin`、`InitializeComponent`、主 LibVLC、缩略图服务、设置加载、`ctor:ready`、`window:Loaded` 等阶段，便于定位后续启动问题。
- 导播台功能和 v261207A 的界面/工作流保持不变。

## v261207C XAML 资源前向引用启动崩溃修复

- 现象：v261207B 启动后仍无窗口；`startup.log` 仅记录 `ctor:begin`，`crash-logs` 中出现 `XamlParseException`，提示“无法找到名为 `CompactButton` 的资源”。
- 根因：`App.xaml` 第 163 行的 `IconButton` 使用 `BasedOn="{StaticResource CompactButton}"`，但 `CompactButton` 定义在第 170 行。WPF 同一 `ResourceDictionary` 内的 `StaticResource` 不支持前向引用，编译期不报错，`Application.DoStartup()` 加载 BAML 时抛出异常，`MainWindow` 尚未来得及创建。
- 修复：将 `CompactButton` 样式移动到 `IconButton` 之前，样式内容不变；用脚本对 `App.xaml` 全部 32 个资源键及引用顺序做静态审计，确认这是唯一的前向引用。
- 该缺陷与 v261207B 修复的缩略图线程阻塞无关；v261207B 的线程修复继续保留。
- 导播台功能与界面不变。

## v261210C PGM 视频、布局与网页新窗口

### PGM 视频媒体绑定

- 根因：v261210A 异步化 `ShowVideoScene()` 时漏掉了媒体对象，当前代码只调用 `player.Play()`；LibVLC 没有可播放的 `Media`，因此 PGM 没有画面、进度条不动、播放按钮无效，而 PVW 使用 `player.Play(new Media(...))` 所以正常。
- 修复：`ShowVideoScene()` 在播放前统一构造 `new Media(_libVlc, path, FromType.FromPath)` 并调用 `Play(media)`；缓存播放器重播时同样重新绑定媒体，避免旧媒体或已停止状态导致无声无画。
- 媒体播放失败时释放临时 `Media`，写 `media.log`，并在状态栏提示；保留 v261210B 的“先挂载 VideoView、后台应用音频设置”顺序。

### PGM/NEXT 布局

- PGM 顶部只保留标题、ON AIR/彩排徽标和状态；进度条、时间、暂停/停止/回起点/逐帧按钮移到画面右侧的半透明竖向控制栏。
- PGM 主体列宽调整为 `1.25* : 48 : 1.05*`，减少箭头占用并保持画面优先；场景标题标签移到左下角，避免被右侧控制栏遮挡。
- NEXT 改为画面优先：左侧为缩略图/图文预览，右侧 168px 信息栏显示标题、类型、快捷键、简介和手动/自动状态；无下一节目时隐藏信息栏并居中显示空状态。

### 网页新窗口

- 首次 `EnsureCoreWebView2Async()` 后订阅 `CoreWebView2.NewWindowRequested`。
- 事件处理设置 `e.Handled = true`，把 http/https 新地址导航到当前 `WebSurface`，让 `target=_blank` 和 `window.open` 留在 PGM 主画面。
- 空地址和非 http/https 地址只写 `media.log`，不打开外部浏览器窗口。

## v261210B 视频显示、NEXT 刷新与彩色节目卡

### 视频/PVW 创建顺序解耦

- 问题路径：`ShowVideoScene()` 在创建 `VideoView` 之前 `await` 一个同时创建 `MediaPlayer` 并调用 `ApplyAudioSettings()` 的任务。音频设备异常或 WASAPI 初始化阻塞时，后台任务不返回，视频视图永远不会挂到 PGM，`_videoPlayers` 也没有条目。
- 修复：播放器创建与音频设置分离。先快速创建 `MediaPlayer`，立即创建并加入 `VideoView`，再在后台启动 `Play()`；`ApplyAudioSettings()` 作为独立的 fire-and-forget 任务，失败只记录日志，不阻断画面。
- PVW 的 `StartPvwPreview()` 同样先挂载播放器和视频视图，再后台应用音频设置，保证视频预览和本地彩排不被音频初始化卡住。
- `ShowVideoScene()` 增加请求、播放器创建、视图加入、Play 返回和失败日志；视频文件不存在、播放失败、异常路径都会刷新 PGM 并保留当前节目信息。

### NEXT 面板刷新

- `SetAsNext_OnClick()` 设置手动下一节目后改为调用 `UpdatePgmPanel()`，同时刷新 NEXT 标题、类型、快捷键、简介和缩略图。
- 视频启动失败时不再立即清空 `_activeVisualScene`，避免 `UpdatePgmNextScenePanel()` 因当前节目为空而显示“暂无下一节目”。

### 彩色节目卡

- `SceneDefinition` 新增 `[JsonIgnore] CardBackground` 画刷，仅用于界面，不写入 Profile。
- `RefreshSceneList()` 与启动加载按节目索引分配低饱和度深色色块；选中状态只覆盖黄色边框，在播和 MISSING 仍使用红色状态背景。

## v261210A 媒体线程隔离、MISSING 检测与 SETUP 安装包

### MP3 与视频编辑死机修复

- 新增 `AudioPlaybackService`：单一 PGM 音频播放器，`Play/Pause/Seek/Volume/SetAudioOutput` 在专用串行命令线程执行，`Stop/Dispose` 在独立清理线程执行；UI 线程只发命令，不等待 LibVLC 返回。
- 每次播放递增 generation；停止时先摘除 `_player`、清空 `_activeAudioScene`，再把旧播放器交给后台清理。旧 `Play()` 即使仍在阻塞，返回后也不会重新挂上已停止的播放器。
- `MediaPlayerStateCache` 订阅 `TimeChanged/LengthChanged/Playing/Paused/Stopped/EndReached/EncounteredError`，PGM/PVW 信息、按钮和进度条只读缓存，不再从 UI 线程查询 `Time/Length/IsPlaying`。
- 拖动进度条时只更新滑块和文字，鼠标释放时执行一次 seek；PVW 预览 seek 在后台线程执行，推入 PGM 时使用 `_pvwSeekPosition` 续播。
- 视频播放器释放、PVW 预览释放、音量/音频输出更新、逐帧控制全部移出 UI 线程；异步创建的视频在 `_activeVisualScene` 已变化时丢弃，避免 A.MP4→B.MP4 保存时旧播放器回挂。
- PVW 预览的 `StartPvwPreview()` 使用 assigned/generation 双重保护，`StopPvwPreview()` 与异步 `Play()` 竞态时不会重复释放播放器。

### 节目单 MISSING 检测

- 新增 `SceneAvailabilityService`：本地媒体/图片检查 `File.Exists`；外部窗口和应用窗口通过 `ExternalWindowService.Exists(title, processName)` 在当前可见窗口列表中匹配；URL、文本、占位节目不按文件缺失处理。
- `SceneDefinition` 新增仅运行时使用的 `IsMissing`、`MissingReason`（`[JsonIgnore]`），不写入 Profile；`RefreshSceneList()`、启动加载、Profile 导入、保存/删除节目和侧栏“重新检测”都会刷新。
- 节目卡缩略图左下角显示红色 `MISSING` 徽标，卡片边框变红，ToolTip 显示完整路径或窗口标题/进程；PVW 也显示 `MISSING · 原因`。
- `ActivateScene()` 在推入前重新检测；MISSING 节目直接拒绝，不创建 LibVLC 播放器、不激活外部窗口，只在状态栏说明原因。

### SETUP 安装包

- 新增 `installer/SceneDirector.iss`，使用 Inno Setup 将 `dotnet publish --self-contained true` 输出打包为 `SceneDirector-v261210A-Setup.exe`。
- 默认安装到 `%LocalAppData%\Programs\SceneDirector`，`PrivilegesRequired=lowest`；创建开始菜单快捷方式，桌面快捷方式为可选任务。
- 不添加任何 `[InstallDelete]`/`[UninstallDelete]` 清理 `%AppData%\SceneDirector`；覆盖安装只更新程序文件，保留 Profile、设置、备份、截图、录屏和日志。
- Windows CI 在 publish 后安装 Inno Setup、生成 SETUP、输出 `SHA256SUMS.txt`，并同时上传 `SceneDirector-win-x64` 与 `SceneDirector-Setup` 两个 artifact。

## v261209A 彩排、进度控制、音频诊断与布局调整

### 本机彩排

- 顶部新增“本机彩排”按钮；`_isRehearsalMode` 与 `_isPresentationMode` 互斥，彩排期间禁用“演播开始！”和“清除所有”，`RehearsalBadge` 显示“彩排”，演出时长从进入彩排开始计时。
- 不创建 `PresentationWindow` / `OverlayWindow`，`MediaFrame` 留在 PGM；视频、图片、文字、网页、保底图和标题在 PGM 内输出。
- 外部窗口/应用程序场景不调用 `TryActivate`，改为 `RehearsalPlaceholder` 显示标题、类型和来源；避免把 PPT/浏览器拉到前台。
- 黑场在彩排/普通导播台只显示 `PgmBlackoutOverlay`；正式演播仍使用独立覆盖窗口的全屏黑场。返回快捷键在彩排中等同于“结束彩排”。
- 退出彩排停止全部内部媒体、PVW 预览、文字/网页叠加，恢复保底画面并清零计时。

### 结束演播媒体清理

- `ReturnToDirector()` 在关闭演示窗口前后调用 `StopPvwPreview()`、`StopAllInternalMedia()` 和 `ClearRuntimeProgramState()`，停止 `_audioPlayer`、全部 `_videoPlayers`、WebView2、文字叠加和标题；解决“关闭演播后音乐继续响、后台进程未清空”。
- 主窗口 `Closed` 同样停止媒体与 PVW 预览并释放测试音频播放器。

### PGM/PVW 进度与暂停

- PGM 顶部新增 `PgmProgressSlider` 和 `PgmProgressTime`，由 250ms 计时器刷新视频/音频 `Time` 与 `Length`；拖拽或键盘调整时写入当前 `MediaPlayer.Time`，视频保持当前播放/暂停状态。
- PVW 媒体新增独立 `_pvwPreviewPlayer` 和 `PvwVideoView`：视频加载后暂停在首帧，音频加载后暂停；拖动 `PvwProgressSlider` 会暂停预览、定位并定格。
- `PvwProgressPanel` 对音频和视频都显示；PVW 音频可点击 `▶` 预听、拖动定位，推入 PGM 时从 `_pvwSeekPosition` 继续。
- `PushPreviewToPgm()` 和场景快捷键通过 `_pendingStartSceneId` / `_pendingStartPosition` 传递起点；`PlayAudioScene()`、`ShowVideoScene()` 在 `Playing` 后设置 `Time`。
- `PgmPauseButton` / `PvwPauseButton` 使用 `⏸` / `▶` 明确状态；暂停只暂停，不释放播放器；停止仍释放媒体。PGM/PVW 的 `■`、`⏮`、`◀|`、`|▶` 保留。
- 删除“到节目尾”入口；代码中未发现该按钮，因此无需保留。

### 布局与绿色箭头

- 顶部“演播开始！”按钮减小 Padding/字号；PVW 固定高度从 300 降到 260，PGM/NEXT 获得更多高度。
- PGM 状态、进度和播放控制位于画面外的顶部信息区；PVW 控制按钮移到右侧信息栏；NEXT 标题、类型、快捷键和简介移到缩略图上方，画面下方不再放文字/按钮。
- PVW 最右侧新增 `PvwSetNextArrowButton` 绿色向上大箭头，点击调用 `SetAsNext_OnClick`；原底部绿色文字按钮移除，左侧红色“推入 PGM”箭头保留。

### 音频输出与 PPT 独占

- `AppSettings` 新增 `AudioOutputModule` / `AudioOutputDevice` / `AudioOutputDeviceName`；`SceneStore.NormalizeSettings` 保留并规范化旧配置。
- 演示设置新增“音频输出”页，枚举 `mmdevice`、`directsound`、`waveout` 及设备；提供测试音，使用 `_testAudioPlayer` 和临时 WAV 验证所选链路。
- v261210D 起，PGM/PVW/测试播放器在 `Play()` 前通过 `AudioOutputCatalog.ConfigureMedia()` 把 `:aout` / `:audio-device` 配置到新 `Media` 上，不再调用 `SetAudioOutput` / `SetOutputDevice` 热切换正在播放的播放器。音频输出设置从下一次媒体绑定生效，避免 PVW 或测试音抢占 PGM 音频设备。
- PVW 视频使用 `:no-audio`；所有 PVW 播放器默认 `Volume=0/Mute=true`，音频节目显式点击 ▶ 才预听。PGM 正在输出音频/视频时拒绝 PVW 预听；播放器释放先静音，再在独立后台线程 `Stop/Dispose`。
- 主 LibVLC 去掉 `--quiet`，订阅 `LibVLC.Log`；警告/错误、模块、设备、音量、Mute、State、OutputDevice 写入 `%AppData%\SceneDirector\media.log`。
- PowerPoint 以 WASAPI 独占模式占用设备时，用户态无法可靠绕过；提供换模块/换设备、测试音和错误提示，不默认抢占 PPT 会话。
