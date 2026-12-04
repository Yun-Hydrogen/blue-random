// ==============================================================================
// 文件: AudioPayloads.cs
// 命名空间: BlueRandom.Modules.AudioProvider
// 作用: 音频服务 IPC 指令的强类型载荷契约。
//       所有播放/停止/调音请求均通过这些 DTO 在模块间传递，保持与 IpcBroker 解耦。
// ==============================================================================

namespace BlueRandom.Modules.AudioProvider;

/// <summary>
/// 音频播放请求。资源按优先级解析：<see cref="ResourceId"/> 优先，失败后退回 <see cref="BuiltinKey"/>。
/// </summary>
public sealed class AudioPlayRequest
{
    /// <summary>播放音量百分比（0-100），与配置项 soundVolume / musicVolume 同量纲。</summary>
    public int VolumePercent { get; set; } = 80;

    /// <summary>淡入时长（毫秒），0 表示立即达到目标音量。</summary>
    public int FadeInMs { get; set; }

    /// <summary>淡出时长（毫秒），供停止时使用。</summary>
    public int FadeOutMs { get; set; }

    /// <summary>是否循环播放。</summary>
    public bool Loop { get; set; }

    /// <summary>播放起始位置（秒），循环时每轮均从该位置重新开始。</summary>
    public double StartSeconds { get; set; }

    /// <summary>自定义资源 ID（customs/custom_xxx.yaml），为空时回退内置资源。</summary>
    public string? ResourceId { get; set; }

    /// <summary>内置资源键名（如 "button_click.wav"），来自 ResourceCache 内存缓存。</summary>
    public string? BuiltinKey { get; set; }
}

/// <summary>
/// 停止请求。
/// </summary>
public sealed class AudioStopRequest
{
    /// <summary>淡出时长（毫秒），0 表示立即停止。</summary>
    public int FadeOutMs { get; set; }
}

/// <summary>
/// 运行期音量调整请求，用于配置热更新（不重启当前曲目）。
/// </summary>
public sealed class AudioVolumeRequest
{
    /// <summary>目标音量百分比（0-100）。</summary>
    public int VolumePercent { get; set; }
}
