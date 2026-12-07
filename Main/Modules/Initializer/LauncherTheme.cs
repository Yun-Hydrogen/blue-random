// ==============================================================================
// 文件: LauncherTheme.cs
// 命名空间: BlueRandom.Modules.Initializer
// 作用: 启动器主题数据契约。
//       承载由 Initializer 侧（LauncherThemeBuilder）一次性准备好的启动画面要素：
//       背景立绘、Logo、版本代号与全套派生颜色。
//       视图层（SplashWindow）只消费本对象，不自行获取任何资源或计算配色。
// ==============================================================================

using System.Windows.Media;

namespace BlueRandom.Modules.Initializer;

/// <summary>
/// 启动器主题：由 Initializer 构建、交给启动视图直接呈现的只读数据包。
/// </summary>
public sealed class LauncherTheme
{
    /// <summary>兜底的经典蔚蓝强调色（提取失败时使用）。</summary>
    public static readonly Color FallbackAccent = Color.FromRgb(0x12, 0x8A, 0xFA);

    /// <summary>版本代号，显示于启动器右上角徽标。</summary>
    public string Codename { get; init; } = string.Empty;

    /// <summary>右侧背景立绘（已解码并冻结，可跨线程直接绑定）。</summary>
    public ImageSource? Artwork { get; init; }

    /// <summary>应用 Logo / 窗口图标（已解码并冻结）。</summary>
    public ImageSource? Logo { get; init; }

    /// <summary>主强调色（已按可读性微调），用于边框、进度条、状态文字。</summary>
    public Color Accent { get; init; } = FallbackAccent;

    /// <summary>加深后的同色系，用于投影。</summary>
    public Color AccentDeep { get; init; } = FallbackAccent;

    /// <summary>底板微染底色（白色向强调色极淡混合）。</summary>
    public Color SurfaceTint { get; init; } = Colors.White;

    /// <summary>版本徽标填充色（带透明度）。</summary>
    public Color BadgeFill { get; init; }

    /// <summary>版本徽标边框色（带透明度）。</summary>
    public Color BadgeBorder { get; init; }

    /// <summary>进度条轨道底色（带透明度）。</summary>
    public Color TrackTint { get; init; }

    /// <summary>右侧氛围光晕色（带透明度）。</summary>
    public Color AuraTint { get; init; }

    /// <summary>
    /// 构建一份完全中性的兜底主题：无立绘、经典蔚蓝配色。
    /// 供资源缺失或构建异常时使用，保证启动器始终可正常呈现。
    /// </summary>
    public static LauncherTheme CreateFallback() => BuildFromAccent(FallbackAccent, null, null, string.Empty);

    /// <summary>
    /// 以给定强调色与素材构建主题（颜色派生规则在此集中维护）。
    /// </summary>
    /// <param name="rawAccent">从立绘提取的原始主导色。</param>
    /// <param name="artwork">背景立绘。</param>
    /// <param name="logo">应用 Logo。</param>
    /// <param name="codename">版本代号。</param>
    internal static LauncherTheme BuildFromAccent(Color rawAccent, ImageSource? artwork, ImageSource? logo, string codename)
    {
        Color accent = LauncherThemeBuilder.Lighten(rawAccent, 0.06);
        return new LauncherTheme
        {
            Codename = codename,
            Artwork = artwork,
            Logo = logo,
            Accent = accent,
            AccentDeep = LauncherThemeBuilder.Darken(rawAccent, 0.18),
            SurfaceTint = LauncherThemeBuilder.Mix(Colors.White, rawAccent, 0.055),
            BadgeFill = LauncherThemeBuilder.WithAlpha(accent, 0x1E),
            BadgeBorder = LauncherThemeBuilder.WithAlpha(accent, 0x3C),
            TrackTint = LauncherThemeBuilder.WithAlpha(accent, 0x2E),
            AuraTint = LauncherThemeBuilder.WithAlpha(accent, 0x1C)
        };
    }
}
