// ============================================================================
// 文件名称: AudioFaderTests.cs
// 项目名称: BlueRandom.Tests
// 文件说明: 采样级音量包络 (AudioFader) 的单元测试
// 核心职责: 验证平方律音量换算、淡入淡出的增益推进与运行期音量热更新
// ============================================================================

using System;
using BlueRandom.Modules.AudioProvider;
using NAudio.Wave;
using Xunit;

namespace BlueRandom.Tests;

/// <summary>
/// 采样包络与循环提供器测试集（纯逻辑，不打开任何音频设备）。
/// </summary>
public class AudioFaderTests
{
    /// <summary>
    /// 恒定电平的测试采样源，便于直接观察包络增益。
    /// </summary>
    private sealed class ConstantProvider : ISampleProvider
    {
        private readonly float _value;
        private readonly WaveFormat _format;

        public ConstantProvider(float value, int sampleRate = 1000, int channels = 1)
        {
            _value = value;
            _format = WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, channels);
        }

        public WaveFormat WaveFormat => _format;

        public int Read(Span<float> buffer)
        {
            buffer.Fill(_value);
            return buffer.Length;
        }
    }

    // ========================================================================
    //  平方律音量换算
    // ========================================================================

    [Theory]
    [InlineData(0, 0.0f)]
    [InlineData(10, 0.01f)]
    [InlineData(25, 0.0625f)]
    [InlineData(50, 0.25f)]
    [InlineData(80, 0.64f)]
    [InlineData(100, 1.0f)]
    public void PercentToGain_FollowsSquareLaw(int percent, float expected)
    {
        Assert.Equal(expected, AudioFader.PercentToGain(percent), 4);
    }

    [Fact]
    public void PercentToGain_ClampsOutOfRange()
    {
        Assert.Equal(0f, AudioFader.PercentToGain(-50), 4);
        Assert.Equal(1f, AudioFader.PercentToGain(150), 4);
    }

    [Fact]
    public void PercentToGain_IsMonotonicallyIncreasing()
    {
        float prev = AudioFader.PercentToGain(0);
        for (int p = 1; p <= 100; p++)
        {
            float current = AudioFader.PercentToGain(p);
            Assert.True(current >= prev, $"音量增益必须随百分比单调不减 (在 {p}% 处)");
            prev = current;
        }
    }

    // ========================================================================
    //  增益施加
    // ========================================================================

    [Fact]
    public void Read_WithoutFade_AppliesTargetGainImmediately()
    {
        // 50% → 平方律增益 0.25
        var fader = new AudioFader(new ConstantProvider(1.0f), 50, fadeInMs: 0, fadeOutMs: 0);
        var buffer = new float[10];

        int read = fader.Read(buffer);

        Assert.Equal(10, read);
        Assert.All(buffer, sample => Assert.Equal(0.25f, sample, 3));
    }

    [Fact]
    public void Read_FadeIn_StartsSilentAndReachesTarget()
    {
        // 采样率 1000Hz + 淡入 100ms，正好覆盖 100 个采样点；100% → 增益 1.0
        var fader = new AudioFader(new ConstantProvider(1.0f), 100, fadeInMs: 100, fadeOutMs: 0);
        var buffer = new float[100];

        fader.Read(buffer);

        Assert.True(buffer[0] < 0.05f, "淡入起始应接近静音");
        Assert.True(buffer[buffer.Length - 1] > 0.95f, "淡入结束应达到目标增益");
        for (int i = 1; i < buffer.Length; i++)
        {
            Assert.True(buffer[i] >= buffer[i - 1], "淡入过程增益必须单调不减");
        }
    }

    [Fact]
    public void Read_FadeOut_DecaysToSilence()
    {
        var fader = new AudioFader(new ConstantProvider(1.0f), 100, fadeInMs: 0, fadeOutMs: 10);
        var warmup = new float[1];
        fader.Read(warmup);

        fader.BeginFadeOut(10);
        var buffer = new float[100];
        fader.Read(buffer);

        Assert.True(buffer[0] < 1.0f, "淡出应立即开始衰减");
        for (int i = 1; i < buffer.Length; i++)
        {
            Assert.True(buffer[i] <= buffer[i - 1], "淡出过程增益必须单调不增");
        }
        Assert.True(fader.IsSilent, "淡出结束后必须判定为静音");
    }

    [Fact]
    public void BeginFadeOut_WithZeroDuration_IsSilentImmediately()
    {
        var fader = new AudioFader(new ConstantProvider(1.0f), 100, fadeInMs: 0, fadeOutMs: 0);
        fader.BeginFadeOut(0);

        var buffer = new float[10];
        fader.Read(buffer);

        Assert.All(buffer, sample => Assert.Equal(0f, sample, 5));
        Assert.True(fader.IsSilent);
    }

    [Fact]
    public void SetVolumePercent_UpdatesTargetWithoutRestart()
    {
        var fader = new AudioFader(new ConstantProvider(1.0f), 100, fadeInMs: 0, fadeOutMs: 0);
        // 50% → 增益 0.25
        fader.SetVolumePercent(50);

        var buffer = new float[4];
        fader.Read(buffer);

        Assert.All(buffer, sample => Assert.Equal(0.25f, sample, 3));
        Assert.Equal(0.25f, fader.CurrentVolume, 3);
    }

    [Fact]
    public void Constructor_ClampsVolumePercentOutOfRange()
    {
        var over = new AudioFader(new ConstantProvider(1.0f), 250, 0, 0);
        Assert.Equal(1.0f, over.CurrentVolume, 3);

        var under = new AudioFader(new ConstantProvider(1.0f), -10, 0, 0);
        Assert.Equal(0f, under.CurrentVolume, 3);
    }

    [Fact]
    public void Read_StereoFrames_ApplyGainPerChannel()
    {
        // 50% → 增益 0.25
        var fader = new AudioFader(new ConstantProvider(1.0f, sampleRate: 1000, channels: 2), 50, 0, 0);
        var buffer = new float[20];

        fader.Read(buffer);

        Assert.All(buffer, sample => Assert.Equal(0.25f, sample, 3));
    }

    /// <summary>
    /// 淡出途中改写目标音量不得造成增益跳变（淡出应以起始增益快照为准）。
    /// </summary>
    [Fact]
    public void FadeOut_IgnoresTargetChangeMidway()
    {
        var fader = new AudioFader(new ConstantProvider(1.0f), 100, fadeInMs: 0, fadeOutMs: 100);
        var warmup = new float[1];
        fader.Read(warmup);
        Assert.Equal(1.0f, fader.CurrentVolume, 3);

        fader.BeginFadeOut(100);
        var head = new float[10];
        fader.Read(head);

        // 淡出途中把目标音量改为 10%，不应影响淡出轨迹
        fader.SetVolumePercent(10);
        var tail = new float[10];
        fader.Read(tail);

        Assert.True(tail[tail.Length - 1] < head[head.Length - 1], "淡出应继续下降，不受目标音量改写影响");
        Assert.True(tail[tail.Length - 1] > 0.5f, "淡出中途不应突然跌落到新目标音量附近");
    }
}
