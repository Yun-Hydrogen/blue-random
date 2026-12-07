// ============================================================================
// 文件名称: ConfigMigrationTests.cs
// 项目名称: BlueRandom.Tests
// 文件说明: 旧配置目录迁移与管理员权限归一化的单元测试
// 核心职责: 验证迁移范围（仅用户数据）、非法旧配置保护、幂等标记、备份与
//           UIAccess 依赖管理员的不变量
// ============================================================================

using System;
using System.IO;
using BlueRandom.Modules.ConfigProvider;
using Xunit;

namespace BlueRandom.Tests;

/// <summary>
/// 旧配置迁移与管理员权限归一化测试集（沙箱隔离）
/// </summary>
public class ConfigMigrationTests : IDisposable
{
    private readonly string _sandboxDir;
    private readonly string _legacyDir;
    private readonly string _newDir;

    public ConfigMigrationTests()
    {
        _sandboxDir = Path.Combine(Path.GetTempPath(), "BlueRandom_MigrationTests_" + Guid.NewGuid().ToString("N"));
        _legacyDir = Path.Combine(_sandboxDir, "legacy");
        _newDir = Path.Combine(_sandboxDir, "new");
        Directory.CreateDirectory(_legacyDir);
        Directory.CreateDirectory(_newDir);

        YamlConfigService.OverrideUserDataDir = _newDir;
        YamlConfigService.OverrideLegacyUserDataDir = _legacyDir;
    }

    public void Dispose()
    {
        YamlConfigService.OverrideUserDataDir = null;
        YamlConfigService.OverrideLegacyUserDataDir = null;
        try
        {
            if (Directory.Exists(_sandboxDir))
            {
                Directory.Delete(_sandboxDir, true);
            }
        }
        catch
        {
            // 忽略临时文件释放延迟
        }
    }

    private static string LegacyConfigYaml(string studentName)
    {
        return YamlConfigService.ToYamlWithComments(new RootConfig
        {
            StudentList = new() { new StudentItem { Name = studentName, Weight = 1.0, LetterColor = "gold" } }
        });
    }

    /// <summary>
    /// 验证迁移仅复制用户数据（config.yaml / classes / customs / .SHA256），
    /// 不会复制正在使用的 EBWebView、cache、log.txt 与 uiaccess.dll，并写入幂等标记。
    /// </summary>
    [Fact]
    public void MigrateFromLegacy_CopiesUserDataOnly()
    {
        File.WriteAllText(Path.Combine(_legacyDir, "config.yaml"), LegacyConfigYaml("旧同学"));
        Directory.CreateDirectory(Path.Combine(_legacyDir, "classes"));
        File.WriteAllText(Path.Combine(_legacyDir, "classes", "classes_default.yaml"), "classId: classes_default\nname: 旧班级\nstudentList: []\n");
        Directory.CreateDirectory(Path.Combine(_legacyDir, "customs"));
        File.WriteAllBytes(Path.Combine(_legacyDir, "customs", "custom_001.bin"), new byte[] { 1, 2, 3 });
        File.WriteAllText(Path.Combine(_legacyDir, ".SHA256"), "deadbeef");
        Directory.CreateDirectory(Path.Combine(_legacyDir, "EBWebView"));
        File.WriteAllText(Path.Combine(_legacyDir, "EBWebView", "locked.db"), "runtime");
        Directory.CreateDirectory(Path.Combine(_legacyDir, "cache"));
        File.WriteAllText(Path.Combine(_legacyDir, "cache", "font.bin"), "runtime");
        File.WriteAllText(Path.Combine(_legacyDir, "log.txt"), "old log");
        File.WriteAllBytes(Path.Combine(_legacyDir, "uiaccess.dll"), new byte[] { 0xFF });

        // 新目录已有首次启动生成的默认配置
        File.WriteAllText(Path.Combine(_newDir, "config.yaml"), LegacyConfigYaml("新同学"));

        bool ok = YamlConfigService.MigrateFromLegacy(out string message);

        Assert.True(ok, message);
        Assert.Contains("旧同学", File.ReadAllText(Path.Combine(_newDir, "config.yaml")));
        Assert.True(File.Exists(Path.Combine(_newDir, "classes", "classes_default.yaml")));
        Assert.True(File.Exists(Path.Combine(_newDir, "customs", "custom_001.bin")));
        Assert.True(File.Exists(Path.Combine(_newDir, ".SHA256")));
        Assert.False(Directory.Exists(Path.Combine(_newDir, "EBWebView")));
        Assert.False(Directory.Exists(Path.Combine(_newDir, "cache")));
        Assert.False(File.Exists(Path.Combine(_newDir, "log.txt")));
        Assert.False(File.Exists(Path.Combine(_newDir, "uiaccess.dll")));
        Assert.True(File.Exists(Path.Combine(_newDir, ".legacy-migrated")));
        Assert.False(Directory.Exists(_legacyDir));
        Assert.True(Directory.Exists(_legacyDir + ".migrated"));
    }

    /// <summary>
    /// 验证旧配置损坏时迁移失败，且不会覆盖新目录中已有配置。
    /// </summary>
    [Fact]
    public void MigrateFromLegacy_InvalidConfig_DoesNotOverwrite()
    {
        File.WriteAllText(Path.Combine(_legacyDir, "config.yaml"), "studentList: [unclosed");
        const string newConfig = "protocolVersion: 'Current'\nstudentList: []\n";
        File.WriteAllText(Path.Combine(_newDir, "config.yaml"), newConfig);

        bool ok = YamlConfigService.MigrateFromLegacy(out string message);

        Assert.False(ok);
        Assert.False(string.IsNullOrWhiteSpace(message));
        Assert.Equal(newConfig, File.ReadAllText(Path.Combine(_newDir, "config.yaml")));
        Assert.False(File.Exists(Path.Combine(_newDir, ".legacy-migrated")));
        Assert.True(Directory.Exists(_legacyDir));
    }

    /// <summary>
    /// 验证覆盖前会备份新目录中已存在的 config.yaml。
    /// </summary>
    [Fact]
    public void MigrateFromLegacy_BacksUpExistingConfig()
    {
        File.WriteAllText(Path.Combine(_legacyDir, "config.yaml"), LegacyConfigYaml("旧同学"));
        File.WriteAllText(Path.Combine(_newDir, "config.yaml"), LegacyConfigYaml("新同学"));

        Assert.True(YamlConfigService.MigrateFromLegacy(out _));
        Assert.True(File.Exists(Path.Combine(_newDir, "config.yaml.bak")));
        Assert.Contains("新同学", File.ReadAllText(Path.Combine(_newDir, "config.yaml.bak")));
    }

    /// <summary>
    /// 验证迁移标记存在时不再被视为"存在旧数据"，避免重复迁移覆盖新配置。
    /// </summary>
    [Fact]
    public void HasLegacyUserData_FalseWhenMigrationMarkerExists()
    {
        File.WriteAllText(Path.Combine(_legacyDir, "config.yaml"), LegacyConfigYaml("旧同学"));
        Assert.True(YamlConfigService.HasLegacyUserData());

        File.WriteAllText(Path.Combine(_newDir, ".legacy-migrated"), DateTime.Now.ToString("O"));
        Assert.False(YamlConfigService.HasLegacyUserData());
    }

    /// <summary>
    /// 验证关闭管理员启动时，UIAccess 残留值会被归一化清除。
    /// </summary>
    [Fact]
    public void Normalize_DisablesUiAccessWhenAdminLaunchDisabled()
    {
        var cfg = new RootConfig
        {
            Admin = new AdminConfig { RequireAdminOnLaunch = false, UiAccessEnabled = true }
        };

        var normalized = YamlConfigService.Normalize(cfg);

        Assert.False(normalized.Admin.UiAccessEnabled);
    }

    /// <summary>
    /// 验证目标配置文件只读时保存返回失败，而不是静默假成功。
    /// </summary>
    [Fact]
    public void SaveConfig_ReadOnlyTarget_ReturnsFalse()
    {
        string path = Path.Combine(_newDir, "config.yaml");
        YamlConfigService.WriteDefaultConfig(path);
        File.SetAttributes(path, FileAttributes.ReadOnly);
        try
        {
            bool ok = YamlConfigService.SaveConfig(new RootConfig());

            Assert.False(ok);
        }
        finally
        {
            File.SetAttributes(path, FileAttributes.Normal);
        }
    }
}
