# Splash 视图说明文档

## 概述
`Splash` 视图位于 `Main/Views/Splash`，是应用程序启动时最先呈现给用户的纯原生轻量化启动屏幕窗体（`SplashWindow`）。该窗体在 .NET 运行时与 WPF 应用生命周期就绪后瞬间弹出，直观展示六阶段启动流水线进度、加载状态文案、系统版本代号与应用徽标，并在所有业务线程就绪后平滑淡出退出。

启动器采用**主题化视觉**：主题（立绘、Logo、版本代号与全套配色）由 Initializer 的 `LauncherThemeBuilder` 在启动时构建完成后注入，本视图**只负责渲染**，不自行加载素材、不计算主题色。

---

## 职责边界

| 层 | 负责 |
|---|---|
| `Initializer/LauncherThemeBuilder` | 加载 `launcher.png` 与 Logo、提取主导色、派生配色，产出 `LauncherTheme` |
| `SplashWindow`（本视图） | 消费 `LauncherTheme`，把立绘、配色、代号映射到可视元素；不含任何资源加载或算法 |

---

## 视觉分层结构

底板自底向上分为三层：

1. **底板 BaseBoard** —— 主题色微染背景 + 主题色边框 + 圆角 + 阴影（阴影颜色随主题色加深）。
2. **背景立绘 ArtLayer** —— `launcher.png` 靠右摆放，**高度严格等于可见区域高度**（宽度按图片原始比例换算），整体半透明（`Opacity=0.55`），并通过从左到右的 `OpacityMask` 渐变实现「右显左隐」的虚化过渡，使立绘自然融入左侧内容区。
3. **内容层 ContentLayer** —— 顶部版本代号徽标、中部主标题与状态文字、底部进度条与百分比。

叠加于背景之上的还有一层 **主题色氛围光晕（TintOverlay）**，自左向右以主题色淡淡渗透，衬托立绘并让其与底板自然融合。

---

## 功能清单

### 0. 主题注入与渲染 (`ApplyTheme` / `RenderTheme`)
- **1. 标题**: 启动器主题注入与画面渲染
- **2. 用途**: 接收 Initializer 构建好的 `LauncherTheme`，把背景立绘、全套配色、版本代号与 Logo 映射到可视元素。可在窗体加载前后任意时机注入；若窗体已加载则立即重绘。
- **3. 参数**:
  - `ApplyTheme(LauncherTheme theme)`: 注入主题数据包；传 null 时使用中性兜底主题。
  - `RenderTheme()`: 私有方法，执行实际映射（立绘 → `ArtImage.Source`、配色 → 各控件画刷、代号 → `TxtCodename`、Logo → `LogoImage` 与窗口 `Icon`）。
- **4. 注意事项**:
  - **本视图不加载任何资源、不计算任何颜色**。素材与配色由 `Initializer/LauncherThemeBuilder` 准备，符合「Initializer 准备好一切并交付」的架构约束。
  - 主题注入时机可能晚于 `Loaded`（`StartupPipeline` 在 `Splash.Show()` 之后构建主题），因此内部用 `_isLoaded` 标志判断并支持重复渲染。

---

### 1. 启动屏幕初始化与极速呈现 (`OnLoaded`)
- **1. 标题**: 启动屏幕秒开与元数据装配
- **2. 用途**: 在 WPF `OnStartup` 中直接实例化并调用 `splash.Show()`。窗体加载后将已注入的主题映射到界面，并播放 0.35 秒淡入动画（`FadeInStoryboard`）。
- **3. 参数**:
  - 无显式参数。
  - **返回值** (`void`)。
- **4. 注意事项**:
  - 得益于在 `App.OnStartup` 中前置触发的 `ResourceCache.EarlyInit`，本窗口弹出瞬间即已拥有南西新圆体（`UI.ttf`）私有映射，绝不会出现先显示宋体再跳变字体的界面抖动。
  - 启动立绘 `launcher.png` 由 Initializer 自行加载，**不再经过 `ResourceCache` 预加载**。

---

### 1-b. 背景立绘裁切布局 (`LayoutArtImage`)
- **1. 标题**: `SplashWindow.LayoutArtImage`
- **2. 用途**: 让背景立绘**只显示上部 60%**（底部 40% 裁切），使角色头部与上半身放大成为视觉焦点。绘制高度 = 可见高度 / 0.6，宽度按图片原始比例换算，顶部对齐；溢出部分由 `ArtHost` 的 `ClipToBounds` 裁掉。在窗体尺寸变化（`OnRenderSizeChanged`）时重算。
- **3. 参数**:
  - 无显式参数（读取 `BaseBoard.ActualHeight` 与图片像素尺寸）。
  - **返回值** (`void`)。
- **4. 注意事项**:
  - 可见比例由常量 `VisibleFraction = 0.6` 控制，调整该值即可改变裁切幅度（例如 0.7 保留更多、0.5 只留上半身）。
  - 图片为 `VerticalAlignment="Top"`，因此裁掉的始终是底部；若需保留中部可改为 `Center` 并同时调整绘制高度。
  - 宽度 = 图片宽 × (可见高度 / 图片高)，因此竖构图立绘会向左侧伸展；超出部分由 `ArtHost` 的 `ClipToBounds` 按需裁剪。

---

### 2. 启动流水线进度与状态更新 (`UpdateProgress`)
- **1. 标题**: `SplashWindow.UpdateProgress`
- **2. 用途**: 由 `StartupPipeline` 在执行六阶段初始化（日志、权限预检、配置加载、资源预热、拉起各 UI 线程、完成过渡）时调用，更新进度条填充百分比与底部状态说明文本。
- **3. 参数**:
  - `percent` (`double`): 目标进度百分比数值（0.0 ~ 100.0）。
  - `statusText` (`string`): 当前所处阶段的中文描述文本（如“正在预载入美术资源与字体...”、“正在唤醒各模块独立 UI 线程...”）。
  - **返回值** (`void`)。
- **4. 注意事项**:
  - 进度条宽度变化受 `DoubleAnimation` 伴随 `CubicEase (EaseOut)` 缓动（220ms），进度推进柔和顺滑，无机械跳跃感。
  - 支持跨线程安全调用，内部自动封装 `Dispatcher.Invoke`。

---

### 3. 严重错误状态展示 (`SetErrorState`)
- **1. 标题**: `SplashWindow.SetErrorState`
- **2. 用途**: 当启动过程中遭遇严重错误（例如 `config.yaml` 损坏无法解析）时调用，将状态提示文字切换为绯红色（`Brushes.Crimson`）并显示错误说明。
- **3. 参数**:
  - `errorText` (`string`): 错误原因中文说明。
  - **返回值** (`void`)。
- **4. 注意事项**:
  - 触发后配合 `StartupPipeline` 弹出恢复确认对话框，供用户选择重置为默认配置或退出排查。

---

### 4. 启动就绪平滑淡出与销毁 (`FadeOutAndCloseAsync`)
- **1. 标题**: `SplashWindow.FadeOutAndCloseAsync`
- **2. 用途**: 当所有后台模块、托盘图标与悬浮按钮独立线程均就绪后，以 0.4 秒 `FadeOutStoryboard` 渐隐动画淡出桌面并彻底销毁窗口，将桌面交互权无缝移交常驻的悬浮按钮。
- **3. 参数**:
  - 无参数。
  - **返回值** (`Task`): 异步任务，淡出并完成销毁后 Task 结束。
- **4. 注意事项**:
  - 通过 `TaskCompletionSource` 严格等待 `FadeOutStoryboard.Completed` 事件触发，而后调用 `Close()`，保证绝不发生闪退或黑屏。
