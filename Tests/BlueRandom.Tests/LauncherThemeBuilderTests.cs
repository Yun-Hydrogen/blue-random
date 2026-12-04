// ============================================================================
// 文件名称: LauncherThemeBuilderTests.cs
// 项目名称: BlueRandom.Tests
// 文件说明: 启动器主题构建子模块 (LauncherThemeBuilder) 的单元测试
// 核心职责: 验证主导色提取、HSL 往返转换、颜色派生与主题构建的兜底行为
// ============================================================================

using System;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using BlueRandom.Modules.Initializer;
using Xunit;

namespace BlueRandom.Tests;

/// <summary>
/// 启动器主题构建测试集（纯逻辑，无需真实图片文件）。
/// </summary>
public class LauncherThemeBuilderTests
{
    /// <summary>构造一张纯色位图，用于验证主导色提取。</summary>
    private static BitmapSource SolidBitmap(Color color, int size = 64)
    {
        int stride = size * 4;
        var pixels = new byte[stride * size];
        for (int i = 0; i < size * size; i++)
        {
            pixels[i * 4 + 0] = color.B;
            pixels[i * 4 + 1] = color.G;
            pixels[i * 4 + 2] = color.R;
            pixels[i * 4 + 3] = color.A;
        }
        var bmp = BitmapSource.Create(size, size, 96, 96, PixelFormats.Bgra32, null, pixels, stride);
        bmp.Freeze();
        return bmp;
    }

    // ========================================================================
    //  主导色提取
    // ========================================================================

    [Fact]
    public void ExtractThemeColor_ReturnsFallbackForNull()
    {
        Assert.Equal(LauncherTheme.FallbackAccent, LauncherThemeBuilder.ExtractThemeColor(null));
    }

    /// <summary>纯粉色图应提取出粉色系（色相落在粉红区间）。</summary>
    [Fact]
    public void ExtractThemeColor_PicksPinkFromPinkImage()
    {
        var pink = SolidBitmap(Color.FromRgb(0xE2, 0x66, 0x99));
        Color result = LauncherThemeBuilder.ExtractThemeColor(pink);

        LauncherThemeBuilder.RgbToHsl(result.R, result.G, result.B, out double hue, out double sat, out double lum);
        Assert.True(hue >= 300 || hue <= 20, $"提取结果应为粉色系，实际色相 {hue:0.0}°");
        Assert.True(sat > 0.3, $"提取色应具备足够饱和度，实际 {sat:0.00}");
        Assert.InRange(lum, 0.4, 0.7);
    }

    /// <summary>纯灰白图应因饱和度不足而回退到默认强调色。</summary>
    [Fact]
    public void ExtractThemeColor_FallsBackForGrayscaleImage()
    {
        var gray = SolidBitmap(Color.FromRgb(0x88, 0x88, 0x88));
        Assert.Equal(LauncherTheme.FallbackAccent, LauncherThemeBuilder.ExtractThemeColor(gray));
    }

    [Fact]
    public void ExtractThemeColor_FallsBackForFullyTransparentImage()
    {
        var transparent = SolidBitmap(Color.FromArgb(0, 0xE2, 0x66, 0x99));
        Assert.Equal(LauncherTheme.FallbackAccent, LauncherThemeBuilder.ExtractThemeColor(transparent));
    }

    // ========================================================================
    //  HSL 转换
    // ========================================================================

    [Theory]
    [InlineData(255, 0, 0, 0.0)]
    [InlineData(0, 255, 0, 120.0)]
    [InlineData(0, 0, 255, 240.0)]
    [InlineData(255, 255, 255, 0.0)]
    public void RgbToHsl_ComputesExpectedHue(byte r, byte g, byte b, double expectedHue)
    {
        LauncherThemeBuilder.RgbToHsl(r, g, b, out double h, out _, out _);
        Assert.Equal(expectedHue, h, 0);
    }

    [Fact]
    public void HslToRgb_RoundTripsWithRgbToHsl()
    {
        var original = Color.FromRgb(0xE2, 0x66, 0x99);
        LauncherThemeBuilder.RgbToHsl(original.R, original.G, original.B, out double h, out double s, out double l);
        Color back = LauncherThemeBuilder.HslToRgb(h, s, l);

        Assert.Equal((int)original.R, (int)back.R);
        Assert.Equal((int)original.G, (int)back.G);
        Assert.Equal((int)original.B, (int)back.B);
    }

    // ========================================================================
    //  颜色派生
    // ========================================================================

    [Fact]
    public void Lighten_MovesTowardsWhite()
    {
        var c = Color.FromRgb(100, 100, 100);
        Color lighter = LauncherThemeBuilder.Lighten(c, 0.5);
        Assert.True(lighter.R > c.R && lighter.G > c.G && lighter.B > c.B);
        Assert.Equal(Color.FromRgb(255, 255, 255), LauncherThemeBuilder.Lighten(c, 1.0));
    }

    [Fact]
    public void Darken_MovesTowardsBlack()
    {
        var c = Color.FromRgb(100, 100, 100);
        Color darker = LauncherThemeBuilder.Darken(c, 0.5);
        Assert.True(darker.R < c.R && darker.G < c.G && darker.B < c.B);
        Assert.Equal(Color.FromRgb(0, 0, 0), LauncherThemeBuilder.Darken(c, 1.0));
    }

    [Fact]
    public void Mix_InterpolatesBetweenColors()
    {
        var black = Color.FromRgb(0, 0, 0);
        var white = Color.FromRgb(255, 255, 255);
        Assert.Equal(black, LauncherThemeBuilder.Mix(black, white, 0.0));
        Assert.Equal(white, LauncherThemeBuilder.Mix(black, white, 1.0));
        var half = LauncherThemeBuilder.Mix(black, white, 0.5);
        Assert.InRange(half.R, 126, 129);
    }

    [Fact]
    public void Mix_ClampsRatioOutOfRange()
    {
        var a = Color.FromRgb(10, 20, 30);
        var b = Color.FromRgb(200, 210, 220);
        Assert.Equal(a, LauncherThemeBuilder.Mix(a, b, -1.0));
        Assert.Equal(b, LauncherThemeBuilder.Mix(a, b, 2.0));
    }

    [Fact]
    public void WithAlpha_PreservesRgbAndSetsAlpha()
    {
        var c = Color.FromRgb(0x12, 0x8A, 0xFA);
        Color faded = LauncherThemeBuilder.WithAlpha(c, 0x40);
        Assert.Equal(0x40, faded.A);
        Assert.Equal(c.R, faded.R);
        Assert.Equal(c.G, faded.G);
        Assert.Equal(c.B, faded.B);
    }

    // ========================================================================
    //  主题构建
    // ========================================================================

    /// <summary>兜底主题必须是中性可用的（经典蔚蓝系、无立绘）。</summary>
    [Fact]
    public void CreateFallback_ProducesNeutralUsableTheme()
    {
        var theme = LauncherTheme.CreateFallback();
        Assert.Null(theme.Artwork);
        Assert.Null(theme.Logo);

        // 底板微染：极淡的蓝调白，接近白但不等于纯白
        Assert.True(theme.SurfaceTint.R > 230 && theme.SurfaceTint.G > 230 && theme.SurfaceTint.B > 240,
            "兜底底板应为极淡的蓝调白");

        // Accent 是兜底色提亮后的强调色：应比兜底色更亮，且仍在蓝色系
        Color fallback = LauncherTheme.FallbackAccent;
        Assert.False(theme.Accent == fallback, "兜底主题的强调色应为提亮后的派生色");
        Assert.True(theme.Accent.B >= theme.Accent.R, "兜底强调色应保持蓝色系");
        Assert.True(theme.Accent.R >= fallback.R, "提亮后红色分量不应下降");
    }

    /// <summary>素材缺失时应优雅降级为兜底配色，绝不抛出。</summary>
    [Fact]
    public void Build_WithMissingResources_FallsBackGracefully()
    {
        string emptyDir = Path.Combine(Path.GetTempPath(), "BR_ThemeSandbox_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(emptyDir);
        try
        {
            var theme = LauncherThemeBuilder.Build(emptyDir, "TestCodename");
            Assert.NotNull(theme);
            Assert.Equal("TestCodename", theme.Codename);
            // 磁盘无文件：立绘来自程序集嵌入资源，配色从该图提取；关键是不抛异常且配色完整
            Assert.True(theme.Accent.A > 0);
        }
        finally
        {
            try { Directory.Delete(emptyDir, true); } catch { }
        }
    }

    /// <summary>构建结果应携带完整派生配色，且强调色相对于兜底色有区分度。</summary>
    [Fact]
    public void Build_ProducesFullDerivedPalette()
    {
        var theme = LauncherTheme.CreateFallback();

        // 派生色必须真的和强调色不同（徽标/轨道/光晕使用了带透明度的变体）
        Assert.NotEqual(theme.Accent, theme.AccentDeep);
        Assert.NotEqual(theme.Accent, theme.SurfaceTint);
        Assert.NotEqual(0, theme.BadgeFill.A);
        Assert.NotEqual(0, theme.TrackTint.A);
        Assert.NotEqual(0, theme.AuraTint.A);
    }

    /// <summary>加载不存在的图片名必须安全返回 null。</summary>
    [Fact]
    public void LoadImage_ReturnsNullForUnknownFile()
    {
        string emptyDir = Path.Combine(Path.GetTempPath(), "BR_ThemeLoad_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(emptyDir);
        try
        {
            Assert.Null(LauncherThemeBuilder.LoadImage(emptyDir, "not_exists_zzz.png"));
        }
        finally
        {
            try { Directory.Delete(emptyDir, true); } catch { }
        }
    }
}
