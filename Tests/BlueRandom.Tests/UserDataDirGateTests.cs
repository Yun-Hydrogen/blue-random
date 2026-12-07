// ============================================================================
// 文件名称: UserDataDirGateTests.cs
// 项目名称: BlueRandom.Tests
// 文件说明: 数据目录解析与可写性门禁的单元测试
// 核心职责: 验证纯路径解析不产生 IO、可写目录通过、不可写目录返回失败且不抛异常
// ============================================================================

using System;
using System.IO;
using BlueRandom.Modules.ConfigProvider;
using Xunit;

namespace BlueRandom.Tests;

/// <summary>
/// 用户数据目录门禁测试集（沙箱隔离）
/// </summary>
public class UserDataDirGateTests : IDisposable
{
    private readonly string _sandboxDir;

    public UserDataDirGateTests()
    {
        _sandboxDir = Path.Combine(Path.GetTempPath(), "BlueRandom_DirGateTests_" + Guid.NewGuid().ToString("N"));
    }

    public void Dispose()
    {
        YamlConfigService.OverrideUserDataDir = null;
        try
        {
            if (Directory.Exists(_sandboxDir))
            {
                new DirectoryInfo(_sandboxDir).Attributes = FileAttributes.Normal;
                Directory.Delete(_sandboxDir, true);
            }
        }
        catch
        {
            // 忽略临时文件释放延迟
        }
    }

    /// <summary>
    /// 验证纯路径解析不会创建目录，仅返回重定向路径。
    /// </summary>
    [Fact]
    public void GetUserDataDirPath_DoesNotCreateDirectory()
    {
        YamlConfigService.OverrideUserDataDir = _sandboxDir;

        string path = YamlConfigService.GetUserDataDirPath();

        Assert.Equal(_sandboxDir, path);
        Assert.False(Directory.Exists(_sandboxDir));
    }

    /// <summary>
    /// 验证可写目录通过门禁并成功创建目录。
    /// </summary>
    [Fact]
    public void TryEnsureUserDataDir_WritableDirectory_ReturnsTrue()
    {
        YamlConfigService.OverrideUserDataDir = _sandboxDir;

        bool ok = YamlConfigService.TryEnsureUserDataDir(out string path, out string error);

        Assert.True(ok, error);
        Assert.Equal(_sandboxDir, path);
        Assert.True(Directory.Exists(_sandboxDir));
        Assert.Empty(error);
    }

    /// <summary>
    /// 验证目标路径被同名文件占用（无法创建目录）时返回失败且不抛异常。
    /// </summary>
    [Fact]
    public void TryEnsureUserDataDir_BlockedByFile_ReturnsFalseWithoutThrowing()
    {
        Directory.CreateDirectory(_sandboxDir);
        string blockedPath = Path.Combine(_sandboxDir, "blocked");
        File.WriteAllText(blockedPath, "occupied");
        YamlConfigService.OverrideUserDataDir = blockedPath;

        bool ok = YamlConfigService.TryEnsureUserDataDir(out string path, out string error);

        Assert.False(ok);
        Assert.Equal(blockedPath, path);
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    /// <summary>
    /// 验证不可用路径传入 GetUserDataDir 时抛出带路径信息的明确异常。
    /// </summary>
    [Fact]
    public void GetUserDataDir_Unavailable_ThrowsWithPath()
    {
        Directory.CreateDirectory(_sandboxDir);
        string blockedPath = Path.Combine(_sandboxDir, "blocked");
        File.WriteAllText(blockedPath, "occupied");
        YamlConfigService.OverrideUserDataDir = blockedPath;

        var ex = Assert.Throws<IOException>(() => YamlConfigService.GetUserDataDir());

        Assert.Contains(blockedPath, ex.Message);
    }
}
