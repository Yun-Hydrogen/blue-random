// ==============================================================================
// 文件: AudioIpc.cs
// 命名空间: BlueRandom.Modules.AudioProvider
// 作用: 音频服务的对外 IPC 便捷封装。
//       各业务窗口不直接操作播放器，统一通过本类向 IpcModule.Audio 投递指令，
//       由独立的音频线程串行执行，实现播放逻辑与界面渲染的彻底解耦。
// ==============================================================================

namespace BlueRandom.Modules.AudioProvider;

/// <summary>
/// 音频服务 IPC 客户端（发送侧）。
/// </summary>
public static class AudioIpc
{
    /// <summary>
    /// 在指定音轨上播放音频。
    /// </summary>
    /// <param name="track">目标音轨。</param>
    /// <param name="request">播放参数。</param>
    public static void Play(AudioTrack track, AudioPlayRequest request)
    {
        IpcBroker.Send(IpcMessage.Create(
            IpcAction.Post,
            IpcModule.Audio,
            "Play",
            new AudioCommandArgs { Track = track, Payload = request }));
    }

    /// <summary>
    /// 停止指定音轨。
    /// </summary>
    /// <param name="track">目标音轨。</param>
    /// <param name="fadeOutMs">淡出时长（毫秒）；0 表示立即停止。</param>
    public static void Stop(AudioTrack track, int fadeOutMs = 0)
    {
        IpcBroker.Send(IpcMessage.Create(
            IpcAction.Post,
            IpcModule.Audio,
            "Stop",
            new AudioCommandArgs
            {
                Track = track,
                Payload = new AudioStopRequest { FadeOutMs = fadeOutMs }
            }));
    }

    /// <summary>
    /// 启动指定音轨的淡出，时长沿用播放时配置的淡出值。
    /// </summary>
    /// <param name="track">目标音轨。</param>
    public static void FadeOut(AudioTrack track)
    {
        IpcBroker.Send(IpcMessage.Create(
            IpcAction.Post,
            IpcModule.Audio,
            "FadeOut",
            new AudioCommandArgs { Track = track }));
    }

    /// <summary>
    /// 停止全部音轨并释放设备。
    /// </summary>
    public static void StopAll()
    {
        IpcBroker.Send(IpcMessage.Create(IpcAction.Post, IpcModule.Audio, "StopAll"));
    }

    /// <summary>
    /// 热更新演播音频参数（音量），正在播放的曲目不会重启。
    /// </summary>
    /// <param name="props">结果浮窗配置。</param>
    public static void ApplyProps(PickResultDialogConfig props)
    {
        IpcBroker.Send(IpcMessage.Create(IpcAction.Get, IpcModule.Audio, "ApplyProps", props));
    }
}
