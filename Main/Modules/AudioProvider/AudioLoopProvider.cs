// ==============================================================================
// 文件: AudioLoopProvider.cs
// 命名空间: BlueRandom.Modules.AudioProvider
// 作用: 无缝循环采样提供器。在采样域内检测流末尾并回绕到指定起始位置，
//       避免依赖播放器事件回调（旧实现依赖 MediaEnded，在裸消息泵线程上不可靠）。
// ==============================================================================

using System;
using NAudio.Wave;

namespace BlueRandom.Modules.AudioProvider;

/// <summary>
/// 将上游采样源循环回绕的采样提供器。
/// </summary>
internal sealed class AudioLoopProvider : ISampleProvider
{
    private readonly WaveStream _reader;
    private readonly ISampleProvider _source;
    private readonly long _loopStartBytes;
    private int _reentrancy;

    /// <summary>
    /// 初始化循环提供器。
    /// </summary>
    /// <param name="reader">可定位的底层音频流（用于回绕）。</param>
    /// <param name="source">上游采样源。</param>
    /// <param name="loopStartSeconds">每轮回绕后重新开始的位置（秒）。</param>
    public AudioLoopProvider(WaveStream reader, ISampleProvider source, double loopStartSeconds)
    {
        _reader = reader ?? throw new ArgumentNullException(nameof(reader));
        _source = source ?? throw new ArgumentNullException(nameof(source));
        _loopStartBytes = (long)(Math.Max(0, loopStartSeconds) * reader.WaveFormat.AverageBytesPerSecond);
        _loopStartBytes -= _loopStartBytes % reader.WaveFormat.BlockAlign;
    }

    /// <inheritdoc />
    public WaveFormat WaveFormat => _source.WaveFormat;

    /// <inheritdoc />
    public int Read(Span<float> buffer)
    {
        int read = _source.Read(buffer);
        if (read > 0) return read;

        // 流已结束：回绕到起始位置重读一次（避免空读造成播放器停止）
        if (_reentrancy > 0) return 0;
        _reentrancy++;
        try
        {
            _reader.Position = Math.Clamp(_loopStartBytes, 0, Math.Max(0, _reader.Length - 1));
            _reader.Position -= _reader.Position % _reader.WaveFormat.BlockAlign;
            return _source.Read(buffer);
        }
        catch (Exception ex)
        {
            AppLogger.Warn("Audio", $"循环回绕失败: {ex.Message}");
            return 0;
        }
        finally
        {
            _reentrancy--;
        }
    }
}
