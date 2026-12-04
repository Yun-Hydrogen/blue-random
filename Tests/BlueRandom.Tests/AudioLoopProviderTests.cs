// ============================================================================
// 文件名称: AudioLoopProviderTests.cs
// 项目名称: BlueRandom.Tests
// 文件说明: 无缝循环采样提供器 (AudioLoopProvider) 的单元测试
// 核心职责: 验证到达流末尾后能回绕到指定起始位置并继续输出音频数据
// ============================================================================

using System;
using System.IO;
using BlueRandom.Modules.AudioProvider;
using NAudio.Wave;
using Xunit;

namespace BlueRandom.Tests;

/// <summary>
/// 循环回绕逻辑测试集（使用内存 WAV 流，不打开音频设备）。
/// </summary>
public class AudioLoopProviderTests
{
    /// <summary>
    /// 构造一段指定采样数的 16bit 单声道内存 WAV。
    /// </summary>
    private static WaveStream CreateWav(int sampleCount, short amplitude = 1000)
    {
        var ms = new MemoryStream();
        var format = new WaveFormat(1000, 16, 1);
        using (var writer = new WaveFileWriter(ms, format))
        {
            var data = new byte[sampleCount * 2];
            for (int i = 0; i < sampleCount; i++)
            {
                short v = (short)(amplitude * (i % 2 == 0 ? 1 : -1));
                data[i * 2] = (byte)(v & 0xFF);
                data[i * 2 + 1] = (byte)((v >> 8) & 0xFF);
            }
            writer.Write(data, 0, data.Length);
        }
        ms.Position = 0;
        return new WaveFileReader(ms);
    }

    [Fact]
    public void Read_AfterEnd_WrapsBackAndContinuesProducingData()
    {
        using var reader = CreateWav(100);
        var source = reader.ToSampleProvider();
        var loop = new AudioLoopProvider(reader, source, loopStartSeconds: 0);

        var buffer = new float[100];
        int totalRead = 0;

        // 连续读取远超原始长度，循环提供器应持续产出数据
        for (int i = 0; i < 10; i++)
        {
            int read = loop.Read(buffer);
            if (read <= 0) break;
            totalRead += read;
        }

        Assert.True(totalRead >= 300, $"循环播放应持续产出数据，实际仅 {totalRead} 个采样点");
    }

    [Fact]
    public void Read_WithLoopStart_WrapsToRequestedOffset()
    {
        using var reader = CreateWav(1000);
        var source = reader.ToSampleProvider();
        // 从 0.5 秒（500 采样点 @1000Hz）开始循环
        var loop = new AudioLoopProvider(reader, source, loopStartSeconds: 0.5);

        var buffer = new float[2500];
        int read = loop.Read(buffer);
        Assert.True(read > 0);

        // 首个缓冲区读完即触发回绕，回绕位置应落在 0.5s 附近
        loop.Read(buffer);
        long expected = (long)(0.5 * reader.WaveFormat.AverageBytesPerSecond);
        Assert.True(reader.Position >= expected - reader.WaveFormat.BlockAlign * 2,
            $"回绕位置应接近 0.5s 处，实际 Position={reader.Position}, 期望约 {expected}");
    }

    [Fact]
    public void Read_ReportsUpstreamWaveFormat()
    {
        using var reader = CreateWav(50);
        var loop = new AudioLoopProvider(reader, reader.ToSampleProvider(), 0);

        Assert.Equal(reader.WaveFormat.SampleRate, loop.WaveFormat.SampleRate);
        Assert.Equal(reader.WaveFormat.Channels, loop.WaveFormat.Channels);
    }
}
