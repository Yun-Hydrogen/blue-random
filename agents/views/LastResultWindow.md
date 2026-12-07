# LastResultWindow 视图说明文档

## 概述
`LastResultWindow` 视图位于 `Main/Views/LastResultWindow`，是 Blue Random 的结果暂留浮窗（`LastResultWindow`）及其配套色彩主题计算引擎（`LrwVisualTheme`）与数据呈现器（`LastResultPresenter`）。该窗体运行在独立的 STA 线程（`Lrw_UI_Thread`）中，当主抽卡演播窗展示完毕且用户在底部横条主动点击「点击此处暂留结果」时，在屏幕右上角常驻滑入显示本轮抽取名单，方便教师在课堂讲解过程中随时回头查看刚抽到的学生名字，支持自定义底色/透明度与线性自动关闭进度条。

---

## 功能清单

### 1. 结果暂留浮窗呈现与方块磁贴两列瀑布流 (`ShowResults` / `PlayEnterAnimation`)
- **1. 标题**: 屏幕右上角平滑滑入呈现与两列瀑布流
- **2. 用途**: 当一轮抽卡结束后用户主动点击暂留时弹出。窗口整体宽 360 DIP（内含 320 DIP 卡片与左右各 20 DIP 投影留白），贴齐主显示器工作区右上角（`Left = workArea.Right - Width; Top = workArea.Top;`），卡片自右侧边缘外（+400 DIP）平滑向左滑入居位。
- **3. 参数**:
  - `payload` (`LrwShowPayload`): 携带抽取学生列表（`CalledStudents`）与抽取时间（`DrawnAt`）。
  - **返回值** (`void`)。
- **4. 注意事项**:
  - 采用 `CubicEase (EaseOut)` 缓动（0.3s），视觉柔和不突兀。
  - **两列定宽平铺**: 单人抽取呈现满宽方块（286 DIP，高 46 DIP，字号 18 DIP 加粗居中）；多人抽取采用居中对齐的 `WrapPanel` 两列平铺，**所有姓名片等宽 134 DIP**（高 40 DIP，字号 15.5 DIP），每列连同 3 DIP 边距实占 140 DIP，两列合计 280 DIP 恰好贴合 286 DIP 内容区并保留两侧各 3 DIP 呼吸空间，网格整齐不参差。
  - 每次重新展示前自动复位滑块位移（`ResetSlide`），并启动新一轮的自动关闭倒计时。

---

### 2. 屏幕右向滑出与防重版本控制 (`HideWindow`)
- **1. 标题**: 平滑滑出隐藏与版本防重机制
- **2. 用途**: 教师点击卡片右上角 ✕ 按钮、底部长条关闭按钮、下一次新抽卡触发、或自动关闭倒计时结束时，卡片从当前实际坐标平滑向屏幕右缘外滑出（0.2s）并调用 `Hide()`。
- **3. 参数**:
  - 无显式入参。
  - **返回值** (`void`)。
- **4. 注意事项**:
  - **动态打断防跳帧**: 若用户在入场动画尚未完成时点击了关闭，滑出动画会自动从“当前实时位移”开始插值滑出，绝不发生突兀瞬移。
  - **版本号锁 (`_hideVersion`)**: 动画完成事件（`Completed`）严格比对版本号，彻底杜绝快速连续触发时旧的完成回调把刚刚新打开的浮窗误关闭的边界 BUG。

---

### 3. 半透明色彩混合引擎 (`LrwVisualTheme.Compute`)
- **1. 标题**: `LrwVisualTheme` 视觉主题计算
- **2. 用途**: 解决半透明浮窗内子元素视觉层级崩坏的核心工具。根据用户配置的底色（HEX）、强调边框色与不透明度（0.1 ~ 1.0），为整张卡片、姓名行背景、品阶徽标底色、✕ 悬停色以及底部进度条计算统一的 Alpha 通道与色彩融合。
- **3. 参数**:
  - `bg` (`string?`): 用户设置的背景色（如 `"#FFFFFF"`）。
  - `accent` (`string?`): 用户设置的强调边框色（如 `"#66CCFF"`）。
  - `opacity` (`double`): 用户设置的不透明度值。
  - **返回值** (`LrwPalette`): 包含卡片各部件预计算好的 32 位 ARGB 色值结构体。
- **4. 注意事项**:
  - 纯半透明卡片若内部子控件使用纯白底色，会产生严重的“实心白块”视觉瑕疵。本算法使子控件的透明度与整张卡片完全一致，仅通过向强调色轻微混合来制造层次感，美观度极高。

---

### 4. 自动关闭进度条与底部长条关闭按钮 (`ProgressScale` / `BottomCloseButton`)
- **1. 标题**: 自动关闭倒计时进度条与底部长条快捷关闭按钮
- **2. 用途**: 浮窗底部具备一根轻量化彩色进度条与一个圆角长条按钮（“点击此处关闭”）。当设置了自动关闭秒数时，进度条在设定秒数内匀速收缩至 0 并关闭窗口；教师亦可随时点击底部的全宽长条胶囊秒级关闭卡片。
- **3. 参数**:
  - 进度条动画由 `LastResultAutoCloseController` 驱动。
- **4. 注意事项**:
  - 若配置的秒数为 0，进度条自动隐藏（`Visibility.Collapsed`），底部的“点击此处关闭”长条按钮依然常驻可用。
  - 鼠标悬停长条按钮时自动点亮为强调色背景与高亮白字，提升点击触控直觉。

---

### 5. 方块数据呈现与品阶配色映射 (`LastResultPresenter`)
- **1. 标题**: `LastResultPresenter` 数据呈现与品阶配色引擎
- **2. 用途**: 将抽取的学生列表（`CalledStudents`）映射为用于 WPF 数据绑定的方块磁贴视图模型集合（`List<LastResultRow>`）。
- **3. 参数**:
  - `BuildRows(IReadOnlyList<CalledStudent> students, double opacity = 1.0)`: 生成包含尺寸、字号、背景与边框画刷的行模型。
  - `ContentWidth` / `MultiColumnBlockWidth` / `SingleBlockWidth`: 布局常量。内容区 286 DIP；多人时每张姓名片固定 134 DIP；单人时占满 286 DIP。
  - `PaletteFor(string? letterColor, double opacity)`: 根据学生品阶（`rainbow`、`gold`、`blue`）换算淡色背景画刷与柔和边框画刷，并注入卡片的不透明度。
  - **返回值** (`List<LastResultRow>`): 包含 `Name`、`BackgroundBrush`、`BorderBrush`、`BadgeBrush`、`BlockWidth`、`BlockHeight`、`FontSize` 的实体列表。
- **4. 注意事项**:
  - **品阶淡色规范**:
    - 彩光 (`rainbow`): 淡雅紫粉底色 `#F6EEFF` + 柔紫边框 `#DFCAFF`
    - 金光 (`gold`): 暖金奶黄底色 `#FFF9E6` + 柔金边框 `#FFE194`
    - 蓝光 (`blue`): 天蓝微风底色 `#EDF8FF` + 浅蓝边框 `#BCE4FF`
  - **两列定宽贴合契约**: 单人抽取为 286 DIP 满宽方块（字号 18 DIP 加粗居中）；多人抽取**所有姓名片等宽 134 DIP**（不随字数伸缩），字号 15.5 DIP SemiBold，高度 40 DIP。因 `DataTemplate` 中 `Margin="3"`，每列实占 140 DIP，两列合计 280 DIP，内容区 286 DIP，**两侧各余 3 DIP 作为呼吸空间**——网格整齐贴合边缘，不再参差不齐。
  - **无圆点干扰**: 项模板中移除了圆点徽标，文字直接在淡色磁贴中居中呈现。
  - **画刷冻结**: 所有由 `BrushOf` 生成的 `SolidColorBrush` 均显式调用 `Freeze()`，避免跨 STA 线程或绑定的性能损耗。
