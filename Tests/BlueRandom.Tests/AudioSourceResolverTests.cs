// ============================================================================
// 文件名称: AudioSourceResolverTests.cs
// 项目名称: BlueRandom.Tests
// 文件说明: 音频资源解析器 (AudioSourceResolver) 的单元测试
// 核心职责: 验证容器魔数识别、内容寻址临时文件命名与扩展名规范化
// ============================================================================

using System;
using System.IO;
using System.Text;
using BlueRandom.Modules.AudioProvider;
using BlueRandom.Modules.ConfigProvider;
using Xunit;

namespace BlueRandom.Tests;

/// <summary>
/// 音频资源解析与落地测试集（沙箱隔离）。
/// </summary>
public class AudioSourceResolverTests : IDisposable
{
    private readonly string _sandboxDir;

    public AudioSourceResolverTests()
    {
        _sandboxDir = Path.Combine(Path.GetTempPath(), "BlueRandom_AudioTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_sandboxDir);
        YamlConfigService.OverrideUserDataDir = _sandboxDir;
    }

    public void Dispose()
    {
        YamlConfigService.OverrideUserDataDir = null;
        try
        {
            if (Directory.Exists(_sandboxDir)) Directory.Delete(_sandboxDir, true);
        }
        catch
        {
            // 忽略临时文件释放延迟
        }
    }

    [Fact]
    public void DetectExtension_IdentifiesOgg()
    {
        byte[] ogg = { 0x4F, 0x67, 0x67, 0x53, 0x00, 0x02, 0x00, 0x00 };
        Assert.Equal(".ogg", AudioSourceResolver.DetectExtension(ogg));
    }

    [Fact]
    public void DetectExtension_IdentifiesWav()
    {
        byte[] wav =
        {
            0x52, 0x49, 0x46, 0x46, 0x24, 0x00, 0x00, 0x00,
            0x57, 0x41, 0x56, 0x45, 0x66, 0x6D, 0x74, 0x20
        };
        Assert.Equal(".wav", AudioSourceResolver.DetectExtension(wav));
    }

    [Fact]
    public void DetectExtension_IdentifiesFlac()
    {
        byte[] flac = { 0x66, 0x4C, 0x61, 0x43, 0x00, 0x00, 0x00, 0x22 };
        Assert.Equal(".flac", AudioSourceResolver.DetectExtension(flac));
    }

    [Fact]
    public void DetectExtension_IdentifiesMp3ById3()
    {
        byte[] mp3 = { 0x49, 0x44, 0x33, 0x04, 0x00, 0x00, 0x00, 0x00 };
        Assert.Equal(".mp3", AudioSourceResolver.DetectExtension(mp3));
    }

    [Fact]
    public void DetectExtension_IdentifiesMp3ByFrameSync()
    {
        byte[] mp3 = { 0xFF, 0xFB, 0x90, 0x64, 0x00, 0x00, 0x00, 0x00 };
        Assert.Equal(".mp3", AudioSourceResolver.DetectExtension(mp3));
    }

    [Fact]
    public void DetectExtension_IdentifiesM4a()
    {
        byte[] m4a =
        {
            0x00, 0x00, 0x00, 0x20, 0x66, 0x74, 0x79, 0x70,
            0x4D, 0x34, 0x41, 0x20, 0x00, 0x00, 0x00, 0x00
        };
        Assert.Equal(".m4a", AudioSourceResolver.DetectExtension(m4a));
    }

    [Fact]
    public void DetectExtension_ReturnsNullForUnknown()
    {
        byte[] unknown = { 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08 };
        Assert.Null(AudioSourceResolver.DetectExtension(unknown));
    }

    [Fact]
    public void DetectExtension_ReturnsNullForTooShortBuffer()
    {
        Assert.Null(AudioSourceResolver.DetectExtension(ReadOnlySpan<byte>.Empty));
        Assert.Null(AudioSourceResolver.DetectExtension(new byte[] { 0x4F, 0x67 }));
    }

    /// <summary>
    /// 相同内容必须复用同一文件；内容变化必须生成新文件（防串音）。
    /// </summary>
    [Fact]
    public void Materialize_UsesContentHashAndReusesIdenticalBytes()
    {
        byte[] ogg1 = Encoding.ASCII.GetBytes("OggS-content-a");
        byte[] ogg2 = Encoding.ASCII.GetBytes("OggS-content-b");

        string first = AudioSourceResolver.Materialize("custom_001", ogg1, ".ogg");
        string again = AudioSourceResolver.Materialize("custom_001", ogg1, ".ogg");
        string changed = AudioSourceResolver.Materialize("custom_001", ogg2, ".ogg");

        Assert.True(File.Exists(first));
        Assert.Equal(first, again);
        Assert.NotEqual(first, changed);
        Assert.EndsWith(".ogg", first);
        Assert.Contains("custom_001_", Path.GetFileName(first));
    }

    /// <summary>
    /// 文件名中的非法字符必须被净化，避免写盘失败。
    /// </summary>
    [Fact]
    public void Materialize_SanitizesInvalidFileNameCharacters()
    {
        byte[] data = Encoding.ASCII.GetBytes("OggS-sanitize");
        string path = AudioSourceResolver.Materialize("bad:name*with?chars", data, ".ogg");

        Assert.True(File.Exists(path));
        Assert.DoesNotContain(':', Path.GetFileName(path));
        Assert.DoesNotContain('*', Path.GetFileName(path));
        Assert.DoesNotContain('?', Path.GetFileName(path));
    }

    /// <summary>
    /// 非音频自定义资源（Base64 不可解码）必须安全返回 null，不得抛异常。
    /// </summary>
    [Fact]
    public void ResolveToFile_ReturnsNullWhenResourceMissing()
    {
        Assert.Null(AudioSourceResolver.ResolveToFile("custom_not_exists", null));
        Assert.Null(AudioSourceResolver.ResolveToFile(null, "not_exists.wav"));
    }
}
