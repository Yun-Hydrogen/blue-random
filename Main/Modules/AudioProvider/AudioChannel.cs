// ==============================================================================
// 文件: AudioChannel.cs
// 命名空间: BlueRandom.Modules.AudioProvider
// 作用: 单条音轨的运行时封装。持有一条音轨的解码流、采样包络与输出播放器，
//       负责启停、音量热更新与资源释放。
//       所有成员只允许在音频服务线程内访问，内部不加锁。
// ==============================================================================

using System;
using System.Threading;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace BlueRandom.Modules.AudioProvider;

/// <summary>
/// 单条音轨的播放通道。
/// </summary>
internal sealed class AudioChannel : IDisposable
{
    private readonly IWavePlayer _output;
    private readonly WaveStream _reader;
    private readonly AudioFader _fader;
    private readonly int _defaultFadeOutMs;
    private readonly System.Threading.Timer _fadeWatchdog;
    private readonly Action<AudioChannel>? _onFadeCompleted;
    private int _disposed;
    private bool _fadingOut;

    /// <summary>
    /// 初始化播放通道并立即开始播放。
    /// </summary>
    /// <param name="output">已构建的音频输出设备。</param>
    /// <param name="reader">音频解码流。</param>
    /// <param name="fader">采样包络。</param>
    /// <param name="defaultFadeOutMs">默认淡出时长（毫秒）。</param>
    /// <param name="onFadeCompleted">淡出看门狗触发时的回调（用于把释放动作投回音频线程）。</param>
    public AudioChannel(
        IWavePlayer output,
        WaveStream reader,
        AudioFader fader,
        int defaultFadeOutMs,
        Action<AudioChannel>? onFadeCompleted = null)
    {
        _output = output ?? throw new ArgumentNullException(nameof(output));
        _reader = reader ?? throw new ArgumentNullException(nameof(reader));
        _fader = fader ?? throw new ArgumentNullException(nameof(fader));
        _defaultFadeOutMs = defaultFadeOutMs;
        _onFadeCompleted = onFadeCompleted;
        _fadeWatchdog = new System.Threading.Timer(
            _ => _onFadeCompleted?.Invoke(this),
            null,
            System.Threading.Timeout.Infinite,
            System.Threading.Timeout.Infinite);
    }

    /// <summary>获取采样包络（供音量调整）。</summary>
    public AudioFader Fader => _fader;

    /// <summary>获取默认淡出时长（毫秒）。</summary>
    public int DefaultFadeOutMs => _defaultFadeOutMs;

    /// <summary>获取当前是否已启动淡出。</summary>
    public bool IsFadingOut => _fadingOut;

    /// <summary>停止播放并释放全部资源。可由淡出看门狗或强制停止调用，重复调用安全。</summary>
    public void Stop()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        try { _output.Stop(); } catch (Exception ex) { AppLogger.Warn("Audio", $"停止输出异常: {ex.Message}"); }
        Dispose();
    }

    /// <summary>
    /// 启动淡出。淡出由采样时钟推进，看门狗仅作兜底回收，避免设备被永久占用。
    /// </summary>
    /// <param name="fadeOutMs">淡出时长（毫秒）；小于等于 0 时使用通道默认值。</param>
    public void BeginFadeOut(int fadeOutMs)
    {
        if (_disposed != 0 || _fadingOut) return;
        _fadingOut = true;
        int ms = fadeOutMs > 0 ? fadeOutMs : _defaultFadeOutMs;
        _fader.BeginFadeOut(ms);
        _fadeWatchdog.Change(ms <= 0 ? 1 : ms + 250, System.Threading.Timeout.Infinite);
    }

    /// <summary>当前是否已淡出至静音。</summary>
    public bool IsSilent => _fader.IsSilent;

    /// <inheritdoc />
    public void Dispose()
    {
        try { _fadeWatchdog.Dispose(); } catch { }
        try { _output.Dispose(); } catch { }
        try { _reader.Dispose(); } catch { }
    }
}
