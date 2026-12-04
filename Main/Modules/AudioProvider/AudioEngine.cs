// ==============================================================================
// 文件: AudioEngine.cs
// 命名空间: BlueRandom.Modules.AudioProvider
// 作用: 独立音频播放服务。
//       独占一条后台线程顺序执行全部播放指令，持有各音轨的播放通道，
//       统一管理抽卡音效、背景音乐与界面点击音的加载、淡变、循环与释放。
//       关键设计：IPC 回调只入队不做重活，避免阻塞 IpcBroker 的单线程分发循环；
//       所有播放器生命周期只在该线程内触碰，无跨线程竞争。
// ==============================================================================

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace BlueRandom.Modules.AudioProvider;

/// <summary>
/// 音频播放服务（单例）。
/// </summary>
public static class AudioEngine
{
    private static readonly ConcurrentDictionary<AudioTrack, AudioChannel> _channels = new();
    private static readonly BlockingCollection<Action> _queue = new();
    private static readonly object _lifeLock = new();
    private static Thread? _thread;
    private static CancellationTokenSource? _cts;
    private static PickResultDialogConfig? _props;
    private static bool _subscribed;
    private static bool _hasOutputDevice = true;
    private static bool _wasapiUnavailable;
    private static DateTime _deviceProbeAfter = DateTime.MinValue;

    /// <summary>
    /// 启动音频服务线程并注册 IPC 监听。幂等，可重复调用。
    /// </summary>
    public static void Initialize()
    {
        lock (_lifeLock)
        {
            if (_thread != null) return;

            _cts = new CancellationTokenSource();
            _thread = new Thread(() => Pump(_cts.Token))
            {
                Name = "Audio_Thread",
                IsBackground = true
            };
            // 音频库与 COM 音频端点均不要求 STA，使用 MTA 避免消息泵依赖
            _thread.SetApartmentState(ApartmentState.MTA);
            _thread.Start();

            if (!_subscribed)
            {
                IpcBroker.Subscribe(IpcModule.Audio, OnIpcMessage);
                _subscribed = true;
            }

            AppLogger.Info("Audio", "音频服务线程已启动");
        }
    }

    /// <summary>
    /// 关闭音频服务线程并释放全部音频设备。
    /// </summary>
    public static void Shutdown()
    {
        lock (_lifeLock)
        {
            if (_thread == null) return;
            if (_subscribed)
            {
                IpcBroker.Unsubscribe(IpcModule.Audio, OnIpcMessage);
                _subscribed = false;
            }
            try { _queue.Add(() => StopAllCore()); } catch { }
            _queue.CompleteAdding();
            _cts?.Cancel();
            _thread = null;
        }
    }

    /// <summary>
    /// 音轨播放总入口：在音频线程上执行。
    /// </summary>
    private static void OnIpcMessage(IpcMessage msg)
    {
        // IPC 分发线程只做入队，立即返回，绝不在此解码或开设备
        switch (msg.Command)
        {
            case "Play":
                if (msg.Payload is AudioCommandArgs playArgs && playArgs.Payload is AudioPlayRequest playReq)
                {
                    Post(() => PlayCore(playArgs.Track, playReq));
                }
                break;

            case "Stop":
                if (msg.Payload is AudioCommandArgs stopArgs)
                {
                    int fade = (stopArgs.Payload as AudioStopRequest)?.FadeOutMs ?? 0;
                    Post(() => StopCore(stopArgs.Track, fade));
                }
                break;

            case "FadeOut":
                if (msg.Payload is AudioCommandArgs fadeArgs)
                {
                    Post(() => FadeOutCore(fadeArgs.Track));
                }
                break;

            case "StopAll":
                Post(StopAllCore);
                break;

            case "ApplyProps":
                if (msg.Payload is PickResultDialogConfig props)
                {
                    Post(() => ApplyPropsCore(props));
                }
                break;

            case "Destroy":
                Post(StopAllCore);
                break;
        }
    }

    private static void Post(Action action)
    {
        try { _queue.TryAdd(action); }
        catch (InvalidOperationException) { /* 队列已关闭 */ }
    }

    private static void Pump(CancellationToken token)
    {
        try
        {
            foreach (var action in _queue.GetConsumingEnumerable(token))
            {
                try { action(); }
                catch (Exception ex) { AppLogger.Warn("Audio", $"音频线程执行异常: {ex.Message}"); }
            }
        }
        catch (OperationCanceledException) { }
        finally
        {
            StopAllCore();
            AppLogger.Info("Audio", "音频服务线程已停止");
        }
    }

    // ========================================================================
    //  播放实现（以下方法仅在音频线程内执行）
    // ========================================================================

    private static void PlayCore(AudioTrack track, AudioPlayRequest req)
    {
        StopCore(track, 0);

        // 无可用音频输出端点时（例如无声卡的远程/精简环境）跳过；每 15 秒重新探测一次，
        // 以便用户后续接入音频设备后无需重启即可恢复播放。
        if (!_hasOutputDevice)
        {
            if (DateTime.UtcNow < _deviceProbeAfter)
            {
                AppLogger.Info("Audio", $"[{track}] 系统无可用音频输出设备，跳过播放");
                return;
            }
            _hasOutputDevice = true;
            _wasapiUnavailable = false;
        }

        // 演播音频受配置开关约束：关闭时静默跳过，并留下可追溯日志
        var props = _props;
        if (props != null)
        {
            if (track == AudioTrack.Sfx && !props.DefaultPlayGachaSound)
            {
                AppLogger.Info("Audio", "[Sfx] 配置已关闭抽取音效，跳过播放");
                return;
            }
            if (track == AudioTrack.Bgm && !props.PlayMusic)
            {
                AppLogger.Info("Audio", "[Bgm] 配置已关闭背景音乐，跳过播放");
                return;
            }
        }

        string? path = AudioSourceResolver.ResolveToFile(req.ResourceId, req.BuiltinKey);
        if (path == null)
        {
            AppLogger.Info("Audio", $"[{track}] 无可用音频资源（ResourceId='{req.ResourceId}', BuiltinKey='{req.BuiltinKey}'），跳过播放");
            return;
        }

        WaveStream? reader = null;
        IWavePlayer? output = null;
        try
        {
            reader = AudioSourceResolver.CreateReader(path);

            if (req.StartSeconds > 0)
            {
                double max = reader.TotalTime.TotalSeconds;
                double start = Math.Min(Math.Max(0, req.StartSeconds), Math.Max(0, max - 0.05));
                reader.CurrentTime = TimeSpan.FromSeconds(start);
            }

            ISampleProvider source = reader.ToSampleProvider();

            if (req.Loop) source = new AudioLoopProvider(reader, source, req.StartSeconds);

            var fader = new AudioFader(source, req.VolumePercent, req.FadeInMs, req.FadeOutMs);
            output = CreateOutput(fader.ToWaveProvider());
            output.Play();

            var channel = new AudioChannel(output, reader, fader, req.FadeOutMs, OnFadeCompleted);
            _channels[track] = channel;

            AppLogger.Info(
                "Audio",
                $"[{track}] 播放: {System.IO.Path.GetFileName(path)} vol={req.VolumePercent}% " +
                $"fadeIn={req.FadeInMs}ms loop={req.Loop} start={req.StartSeconds:0.##}s");
        }
        catch (Exception ex)
        {
            AppLogger.Warn("Audio", $"[{track}] 播放失败 ({System.IO.Path.GetFileName(path)}): {ex.Message}");
            try { output?.Dispose(); } catch { }
            try { reader?.Dispose(); } catch { }
        }
    }

    private static void StopCore(AudioTrack track, int fadeOutMs)
    {
        if (!_channels.TryRemove(track, out var channel)) return;

        if (fadeOutMs > 0)
        {
            // 淡出在音频线程按采样推进，完成后由通道自行释放
            channel.BeginFadeOut(fadeOutMs);
            return;
        }

        channel.Stop();
    }

    private static void FadeOutCore(AudioTrack track)
    {
        if (!_channels.TryRemove(track, out var channel)) return;
        int ms = channel.DefaultFadeOutMs;
        if (ms <= 0)
        {
            channel.Stop();
            return;
        }
        channel.BeginFadeOut(ms);
    }

    /// <summary>
    /// 创建音频输出设备并完成初始化。
    /// 优先使用 WASAPI（低延迟、支持设备热切换）；在远程桌面、无音频会话等
    /// 环境 WASAPI 会以 Core Audio 错误失败，此时自动回退到 WaveOut，
    /// 保证任何环境下至少有一条可用的播放通道。
    /// </summary>
    /// <param name="waveProvider">待播放的波形提供器。</param>
    /// <returns>已初始化的输出设备。</returns>
    private static IWavePlayer CreateOutput(IWaveProvider waveProvider)
    {
        if (!_wasapiUnavailable)
        {
            try
            {
                var wasapi = new WasapiPlayerBuilder().Build();
                wasapi.Init(waveProvider);
                _hasOutputDevice = true;
                return wasapi;
            }
            catch (Exception ex)
            {
                // 记录一次即关闭 WASAPI 通道，后续直接走 WaveOut，避免反复初始化失败
                _wasapiUnavailable = true;
                AppLogger.Warn("Audio", $"WASAPI 输出初始化失败，改用 WaveOut: {ex.Message}");
            }
        }

        try
        {
            var fallback = new WaveOut();
            fallback.Init(waveProvider);
            _hasOutputDevice = true;
            return fallback;
        }
        catch (Exception ex)
        {
            // 两条后端都不可用：通常表示系统没有任何音频输出端点。
            // 暂停重试一段时间，避免持续产生设备打开失败的噪音日志。
            _hasOutputDevice = false;
            _deviceProbeAfter = DateTime.UtcNow.AddSeconds(15);
            AppLogger.Warn("Audio", $"WaveOut 亦失败，判定为当前无可用音频设备: {ex.Message}");
            throw;
        }
    }

    /// <summary>
    /// 淡出看门狗回调：从计时器线程投回音频线程执行释放，避免与解码/输出线程竞争。
    /// </summary>
    /// <param name="channel">已淡出完成的通道。</param>
    private static void OnFadeCompleted(AudioChannel channel) => Post(channel.Stop);

    private static void ApplyPropsCore(PickResultDialogConfig props)
    {
        _props = props;

        if (_channels.TryGetValue(AudioTrack.Sfx, out var sfx))
        {
            sfx.Fader.SetVolumePercent(props.SoundVolume);
        }
        if (_channels.TryGetValue(AudioTrack.Bgm, out var bgm))
        {
            bgm.Fader.SetVolumePercent(props.MusicVolume);
        }
    }

    private static void StopAllCore()
    {
        foreach (var track in new List<AudioTrack>(_channels.Keys))
        {
            if (_channels.TryRemove(track, out var channel))
            {
                channel.Stop();
            }
        }
    }
}
