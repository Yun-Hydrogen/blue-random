// ==============================================================================
// 文件: AudioFader.cs
// 命名空间: BlueRandom.Modules.AudioProvider
// 作用: 采样级音量包络提供器（ISampleProvider）。
//       以音频自身采样时钟推进增益渐变，实现淡入淡出，并支持无缝循环。
//       关键设计：淡变由采样数驱动而非 UI 渲染帧驱动，
//       因此与帧率、窗口动画时长完全解耦，关闭窗口时不会截断淡出过程。
// ==============================================================================

using System;
using NAudio.Wave;

namespace BlueRandom.Modules.AudioProvider;

/// <summary>
/// 在采样域上施加音量包络与循环的采样提供器。
/// </summary>
internal sealed class AudioFader : ISampleProvider
{
    private readonly ISampleProvider _source;
    private readonly int _channels;

    private float _targetVolume;
    private float _currentVolume;
    private float _fadeOutFromVolume;

    private int _fadeInSamples;
    private int _fadeOutSamples;
    private int _fadeSamplesDone;
    private bool _isFadingOut;

    /// <summary>
    /// 将 0-100 的音量百分比换算为感知线性增益。
    /// 采用平方律（gain = p²）：人耳响度近似对数感知，若直接使用 p，
    /// 低段过于陡峭（0→10% 即衰减 20dB），高段几乎无差别。
    /// 平方律让各档听感更均匀，且 0% 仍严格静音。
    /// </summary>
    /// <param name="volumePercent">音量百分比（0-100），越界自动钳制。</param>
    /// <returns>线性增益（0.0 - 1.0）。</returns>
    public static float PercentToGain(int volumePercent)
    {
        float p = Math.Clamp(volumePercent, 0, 100) / 100f;
        return p * p;
    }

    /// <summary>
    /// 以音量百分比初始化采样包络提供器。
    /// </summary>
    /// <param name="source">上游采样源。</param>
    /// <param name="volumePercent">音量百分比（0-100），内部按平方律换算为增益。</param>
    /// <param name="fadeInMs">淡入时长（毫秒）。</param>
    /// <param name="fadeOutMs">淡出时长（毫秒）。</param>
    public AudioFader(ISampleProvider source, int volumePercent, int fadeInMs, int fadeOutMs)
        : this(source, PercentToGain(volumePercent), fadeInMs, fadeOutMs)
    {
    }

    /// <summary>
    /// 初始化采样包络提供器。
    /// </summary>
    /// <param name="source">上游采样源。</param>
    /// <param name="targetVolume">目标线性增益（0.0 - 1.0），调用方需已完成百分比换算。</param>
    /// <param name="fadeInMs">淡入时长（毫秒）。</param>
    /// <param name="fadeOutMs">淡出时长（毫秒）。</param>
    public AudioFader(ISampleProvider source, float targetVolume, int fadeInMs, int fadeOutMs)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
        _channels = source.WaveFormat.Channels;
        _targetVolume = Math.Clamp(targetVolume, 0f, 1f);
        _fadeOutSamples = MsToSamples(fadeOutMs);
        _fadeInSamples = MsToSamples(fadeInMs);
        _currentVolume = _fadeInSamples > 0 ? 0f : _targetVolume;
    }

    /// <summary>波形格式，直接透传上游。</summary>
    public WaveFormat WaveFormat => _source.WaveFormat;

    /// <summary>当前是否处于淡出状态。</summary>
    public bool IsFadingOut => _isFadingOut;

    /// <summary>当前是否已完全静音（淡出结束）。</summary>
    public bool IsSilent => _isFadingOut && _currentVolume <= 0.0001f;

    /// <summary>获取当前实际增益（供诊断）。</summary>
    public float CurrentVolume => _currentVolume;

    /// <summary>
    /// 运行期更新目标音量，不重启播放。正在淡入时保持当前增益平滑过渡到新目标。
    /// </summary>
    /// <param name="volumePercent">目标音量百分比（0-100），内部按平方律换算。</param>
    public void SetVolumePercent(int volumePercent)
    {
        _targetVolume = PercentToGain(volumePercent);
        if (_fadeInSamples == 0 && !_isFadingOut) _currentVolume = _targetVolume;
    }

    /// <summary>开始淡出（若淡出时长为 0 则立即静音）。</summary>
    public void BeginFadeOut(int fadeOutMs)
    {
        _fadeOutSamples = MsToSamples(fadeOutMs);
        _fadeSamplesDone = 0;
        _isFadingOut = true;
        // 记录淡出起始增益：淡出途中即使目标音量被改写，也不会造成跳变
        _fadeOutFromVolume = _currentVolume;
        if (_fadeOutSamples == 0) _currentVolume = 0f;
    }

    /// <summary>
    /// 读取并施加音量包络。
    /// </summary>
    /// <param name="buffer">目标采样缓冲区。</param>
    /// <returns>实际读取的采样数。</returns>
    public int Read(Span<float> buffer)
    {
        int read = _source.Read(buffer);
        if (read <= 0) return read;

        int frames = _channels > 0 ? read / _channels : read;
        for (int i = 0; i < frames; i++)
        {
            AdvanceGain();
            int offset = i * _channels;
            for (int c = 0; c < _channels; c++)
            {
                buffer[offset + c] *= _currentVolume;
            }
        }
        return read;
    }

    private void AdvanceGain()
    {
        if (_isFadingOut)
        {
            if (_fadeOutSamples <= 0) { _currentVolume = 0f; return; }
            _fadeSamplesDone++;
            float t = Math.Clamp((float)_fadeSamplesDone / _fadeOutSamples, 0f, 1f);
            _currentVolume = _fadeOutFromVolume * (1f - t);
            return;
        }

        if (_fadeInSamples > 0 && _fadeSamplesDone < _fadeInSamples)
        {
            _fadeSamplesDone++;
            float t = Math.Clamp((float)_fadeSamplesDone / _fadeInSamples, 0f, 1f);
            _currentVolume = _targetVolume * t;
            return;
        }

        _currentVolume = _targetVolume;
    }

    private int MsToSamples(int ms)
    {
        if (ms <= 0) return 0;
        return (int)((long)WaveFormat.SampleRate * ms / 1000);
    }
}
