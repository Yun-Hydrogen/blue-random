# AudioProvider 模块说明文档

## 概述
`AudioProvider` 模块位于 `Main/Modules/AudioProvider`，是 Blue Random 的**独立音频播放服务**。它将抽取音效（SFX）、抽取背景音乐（BGM）与悬浮按钮点击音（UI）三类音频从各窗口视图中彻底剥离，统一收敛到一条专职后台线程（`Audio_Thread`）上串行播放，通过 `IpcBroker` 以 `IpcModule.Audio` 接收指令。

本模块基于 **NAudio 3.3.0**（WASAPI / WinMM 输出 + Media Foundation 解码）与 **NAudio.Vorbis 3.0.0**（纯托管 NVorbis 解码 ogg）实现，不依赖 WPF 的 `System.Windows.Media.MediaPlayer`，也不依赖任何需要用户自行安装的第三方运行库。

---

## 设计背景（为什么需要独立音频服务）

早期实现将 WPF `MediaPlayer` 直接置于结果演播窗（`Frw_UI_Thread`）与 `System.Media.SoundPlayer` 置于悬浮按钮线程（`Fcb_UI_Thread`），带来三个结构性问题：

1. **`MediaPlayer` 是 `DispatcherObject`**：其 `Open` / `Play` 完成回调与 `MediaOpened` / `MediaEnded` / `MediaFailed` 事件全部经 Dispatcher 投递。而 `DCompResultWindow.Run()` 使用的是裸 Win32 `GetMessageW` 循环、**从未调用 `Dispatcher.Run()`**，导致媒体打开与播放不可靠，连内置 wav 都无声且无法捕获异常。
2. **格式覆盖不足**：Media Foundation 原生不支持 ogg / opus 容器，而前端白名单允许上传 ogg，造成"试听能播、抽取静默"。
3. **音效分散**：三处音频各用不同 API、各自重复实现淡变、循环与音量逻辑，故障点分散且难以统一诊断。

独立音频服务以 **NAudio 的采样流模型**取代 `MediaPlayer`，淡变、循环、音量全在采样域完成，与 UI 帧率、消息泵、窗口动画彻底解耦。

---

## 技术选型

| NuGet 包 | 版本 | 目标框架 | 职责 |
|---|---|---|---|
| `NAudio`（meta） | 3.3.0 | net9.0（兼容 net10.0-windows） | WASAPI / WinMM 输出、Media Foundation 解码、`AudioFileReader`、采样管线 |
| `NAudio.Vorbis` | 3.0.0 | net9.0 | `VorbisWaveReader`，基于 NVorbis 纯托管解码 ogg |

**格式覆盖**

| 扩展名 | 解码路径 |
|---|---|
| `.wav` `.aiff` | `NAudio.Core` 内置解析 |
| `.mp3` `.flac` `.aac` `.m4a` `.wma` | `AudioFileReader` → Media Foundation |
| `.ogg` `.oga` | `VorbisWaveReader` → NVorbis（纯托管） |

> **未选用 `NAudio.SoundFile`**：官方文档明确其 P/Invoke **系统 `libsndfile`（包内不携带二进制）**，需用户自行安装运行库，与项目的单文件发布形态冲突。
>
> **opus / webm 暂不支持**：前端上传白名单已相应收敛并给出提示。

---

## 功能清单

### 1. 音频服务主引擎 (`AudioEngine`)
- **1. 标题**: `AudioEngine` 单例音频服务
- **2. 用途**: 独占一条后台 MTA 线程，串行执行全部播放指令；持有 `AudioTrack` → `AudioChannel` 映射；注册 `IpcModule.Audio` 监听并分发 `Play` / `Stop` / `FadeOut` / `StopAll` / `ApplyProps` 指令。
- **3. 参数**:
  - `Initialize()`: 启动 `Audio_Thread`（`IsBackground = true`，`ApartmentState.MTA`）并注册 IPC 订阅；幂等，重复调用安全。由 `StartupPipeline` 在 Stage 4 调用。
  - `Shutdown()`: 注销订阅、投递 `StopAllCore`、关闭队列写入端并取消线程。
  - **线程模型**: `BlockingCollection<Action>` + `GetConsumingEnumerable()` 串行消费，单条指令内异常独立捕获，不中断循环。
- **4. 注意事项**:
  - **IPC 回调只入队**：`OnIpcMessage` 运行在 `IpcBroker` 的单线程分发任务上，只做 `Post(action)` 后立即返回。解码、文件 IO、设备打开等耗时操作全部下沉到音频线程，避免阻塞全模块消息分发。
  - **配置开关集中判定**：`DefaultPlayGachaSound` / `PlayMusic` 的开关判断在 `PlayCore` 内统一处理（`_props` 由 `ApplyProps` 写入），窗口侧只表达播放意图，不承担业务决策。
  - **输出设备容错链**: `WASAPI → WaveOut`。WASAPI 在远程桌面、无音频会话等环境会以 Core Audio 错误失败，此时自动回退 `WaveOut`；两者皆失败则判定当前无可用音频设备，暂停重试 **15 秒**（`_deviceProbeAfter`），避免每次交互都刷失败日志，同时允许用户后续接入设备后无需重启即可恢复。
  - **释放时序**：淡出由看门狗在 `淡出时长 + 250ms` 后把 `Stop()` 投回音频线程执行，避免计时器线程直接释放正在被解码/输出线程读取的流对象。

---

### 2. 对外 IPC 客户端 (`AudioIpc`)
- **1. 标题**: `AudioIpc` 便捷封装
- **2. 用途**: 供各窗口以强类型方式向音频服务投递指令，屏蔽 `IpcMessage` 的构造细节。
- **3. 参数**:
  - `Play(AudioTrack track, AudioPlayRequest request)`: 在指定音轨播放音频。
  - `Stop(AudioTrack track, int fadeOutMs = 0)`: 停止指定音轨，`fadeOutMs > 0` 时先淡出。
  - `FadeOut(AudioTrack track)`: 按播放时配置的淡出时长启动淡出。
  - `StopAll()`: 停止全部音轨并释放设备。
  - `ApplyProps(PickResultDialogConfig props)`: 热更新音量参数，正在播放的曲目不重启。
- **4. 注意事项**:
  - `FadeOut` 使用 `IpcAction.Post`，`ApplyProps` 使用 `IpcAction.Get`——与项目既有的"上行事件用 Post、下行控制用 Get"约定保持一致。

---

### 3. 采样级音量包络 (`AudioFader`)
- **1. 标题**: `AudioFader`
- **2. 用途**: `ISampleProvider` 实现，在采样域对每个采样点施加线性增益，实现淡入、淡出与运行期音量热更新。
- **3. 参数**:
  - `PercentToGain(int volumePercent)`: **静态换算方法**，将 0–100 百分比按**平方律**转为线性增益（`gain = (p/100)²`），越界自动钳制。
  - 构造函数 `(ISampleProvider source, int volumePercent, int fadeInMs, int fadeOutMs)`：接收百分比，内部走 `PercentToGain`（推荐）。
  - 构造函数 `(ISampleProvider source, float targetVolume, int fadeInMs, int fadeOutMs)`：接收**已换算的增益**，供特殊场景直接控制。
  - `SetVolumePercent(int volumePercent)`: 运行期更新目标音量，同样按平方律换算。
  - `BeginFadeOut(int fadeOutMs)`: 启动淡出；时长为 0 时立即静音。
  - `IsSilent` / `IsFadingOut` / `CurrentVolume`: 状态查询。
- **4. 注意事项**:
  - **音量曲线：平方律**。人耳响度近似对数感知（`dB = 20·log₁₀(amplitude)`）。若把百分比直接当线性振幅（`gain = p`），0→10% 一步就衰减约 20 dB（听感剧变），而 10→100% 总共也只有 20 dB，后半段每档仅 1–2 dB，用户会感觉"只有 0–10% 有明显效果"。改用平方律后各档听感更均匀，且 0% 仍严格静音。对应关系：50%→0.25（-12 dB）、80%→0.64（-3.9 dB）、100%→1.0（0 dB）。
  - **淡变由音频采样时钟推进，与渲染帧率完全无关**。这修正了旧实现"淡出采用指数衰减、1.5s 配置实际需要约 10 秒，且被 200ms 窗口关闭动画硬切"的缺陷。
  - **淡出以起始增益快照为准**：`BeginFadeOut` 记录 `_fadeOutFromVolume`，淡出途中即使 `SetVolumePercent` 改写目标音量也不会造成增益跳变。
  - 增益按**帧**推进（多声道时同一帧的各声道共享同一增益），避免立体声左右失衡。

---

### 4. 无缝循环 (`AudioLoopProvider`)
- **1. 标题**: `AudioLoopProvider`
- **2. 用途**: `ISampleProvider` 实现，在采样域检测流末尾并回绕到指定起始位置，实现 BGM 循环。
- **3. 参数**:
  - 构造函数 `(WaveStream reader, ISampleProvider source, double loopStartSeconds)`：回绕位置按 `AverageBytesPerSecond × seconds` 换算并对齐 `BlockAlign`。
- **4. 注意事项**:
  - **不依赖 `MediaEnded` 事件**：旧实现靠事件回调触发循环，在无 Dispatcher 泵的线程上不可靠；采样域回绕由播放器自身的读取节奏驱动，稳定且无间隙。
  - 回绕时重读一次；重入保护（`_reentrancy`）确保上游仍无数据时返回 0，避免死循环。
  - 回绕位置会被夹取到 `[0, Length - 1]` 并对齐块边界，防止越界抛异常。

---

### 5. 资源解析与解码器工厂 (`AudioSourceResolver`)
- **1. 标题**: `AudioSourceResolver`
- **2. 用途**: 把「自定义资源 ID」或「内置资源键名」解析为可解码的本地文件，并按真实内容选择解码器。
- **3. 参数**:
  - `ResolveToFile(string? resourceId, string? builtinKey)`: 优先 `CustomsStore.LoadCustom` 读取自定义资源；失败或为空时回退 `ResourceCache.GetAudioBytes` 内置资源；均不可用返回 `null`。
  - `CreateReader(string path)`: `.ogg` / `.oga` 返回 `VorbisWaveReader`，其余返回 `AudioFileReader`。
  - `DetectExtension(ReadOnlySpan<byte> bytes)`: 按文件头魔数识别容器格式。
  - `Materialize(string id, byte[] bytes, string ext)`: 写入内容寻址的临时文件。
- **4. 注意事项**:
  - **内容寻址缓存**：临时文件名形如 `{id}_{SHA256 前 8 位}{ext}`，落地于 `%TEMP%\BlueRandom_Audio\`。旧实现以"文件长度是否相等"判定缓存，换歌后长度相同的音频会错误复用旧文件（串音）；哈希命名彻底消除该风险。
  - **原子写入**：先写 `.tmp` 再 `File.Move(overwrite: true)`，避免半写文件被解码器读到。
  - **格式魔数优先于扩展名**：支持 `OggS`（ogg）、`RIFF....WAVE`（wav）、`fLaC`（flac）、`FORM....AIFF`（aiff）、`ID3` / `0xFFEx`（mp3）、`....ftyp`（m4a）。当上传文件名与真实内容不符时（如 ogg 内容配 `.mp3` 后缀），仍能选对解码器。
  - 资源标识中的非法文件名字符会被净化，防止 `Path.Combine` 写盘失败。

---

### 6. 单音轨播放通道 (`AudioChannel`)
- **1. 标题**: `AudioChannel`
- **2. 用途**: 封装一条音轨的运行时状态，持有 `IWavePlayer`、`WaveStream` 与 `AudioFader`，负责启停、淡出与资源释放。
- **3. 参数**:
  - 构造函数 `(IWavePlayer output, WaveStream reader, AudioFader fader, int defaultFadeOutMs, Action<AudioChannel>? onFadeCompleted)`。
  - `Stop()`: 幂等停止并释放（`Interlocked.Exchange` 防重入）。
  - `BeginFadeOut(int fadeOutMs)`: 启动淡出并装载看门狗。
  - `SetVolumePercent` 通过 `Fader` 暴露。
- **4. 注意事项**:
  - **生命周期只在音频线程触碰**，内部不加锁；跨线程访问一律经 `AudioEngine` 队列串行化。
  - 看门狗触发时不直接释放，而是回调 `AudioEngine` 把 `Stop()` 投回音频线程，避免与解码/输出线程竞争。
  - `BeginFadeOut` 具备幂等保护：重复调用不会重置已开始的淡出。

---

## 配置面板试听（前端 WebAudio）

配置面板的「试听」按钮走**前端 WebAudio** 链路（`WebUI/ConfigPanel/views/TabResult.vue`），而非后端 `Audio_Thread`。两条链路并非同一实现，但**刻意保持参数语义一致**：

| 维度 | 后端实际播放 | 前端试听 |
|---|---|---|
| 音量曲线 | `AudioFader.PercentToGain`（平方律） | `percentToGain()`（相同的平方律） |
| 淡入 | 采样域线性 ramp | `GainNode.linearRampToValueAtTime` |
| 淡出 | 采样域线性 ramp（按 `BgmFadeDuration`） | `GainNode` 线性 ramp 后再 `stop()` |
| 音量实时生效 | `SetVolumePercent` 平滑过渡 | `watch` 音量 → 短 ramp 平滑过渡 |
| 起始位置 | `reader.CurrentTime` | `source.start(now, offset)` |

> 历史问题：早期试听使用裸 `HTMLAudioElement`，只赋值一次 `audio.volume`，完全没有淡入淡出、音量改动不生效、且用 `Math.max(0.01, ...)` 把 0 抬到 1%。改用 WebAudio 后三项全部修正。`AudioContext` 必须在用户手势（点击试听按钮）内创建/恢复，否则 Chromium 会挂起。

---

## 线程与资源约束
1. **线程归属**：`AudioEngine._channels`、各 `AudioChannel` 的播放器与解码流对象均只允许在 `Audio_Thread` 上访问。
2. **禁止阻塞 IPC**：`OnIpcMessage` 必须保持 O(1) 入队复杂度。
3. **释放义务**：窗口关闭时应投递 `Stop` / `StopAll`，不得让音轨无限期占用音频设备。
4. **无设备环境**：模块在无声卡环境下优雅降级（跳过播放并记录一次日志），不影响抽卡、悬浮球等核心功能。

---

## 调试与验证

| 观察点 | 位置 / 方式 |
|---|---|
| 音频线程启动 | `log.txt` 出现 `[INFO] [Audio] 音频服务线程已启动` |
| 播放成功 | `[INFO] [Audio] [Sfx] 播放: custom_xxx_ab12cd34.ogg vol=80% fadeIn=1500ms loop=True start=0s` |
| 配置关闭跳过 | `[INFO] [Audio] [Bgm] 配置已关闭背景音乐，跳过播放` |
| 资源缺失 | `[INFO] [Audio] [Sfx] 无可用音频资源（ResourceId='', BuiltinKey='button_click.wav'），跳过播放` |
| 输出设备回退 | `[WARN] [Audio] WASAPI 输出初始化失败，改用 WaveOut: ...` |
| 无音频设备 | `[WARN] [Audio] WaveOut 亦失败，判定为当前无可用音频设备: ...` |
| 播放失败 | `[WARN] [Audio] [Bgm] 播放失败 (xxx.ogg): <异常信息>` |

单元测试位于 `Tests/BlueRandom.Tests/`：`AudioSourceResolverTests.cs`（魔数识别、哈希命名、非法字符净化）、`AudioFaderTests.cs`（淡入淡出增益推进、音量热更新、声道一致）、`AudioLoopProviderTests.cs`（循环回绕与格式透传），均为纯逻辑测试，不打开音频设备。
