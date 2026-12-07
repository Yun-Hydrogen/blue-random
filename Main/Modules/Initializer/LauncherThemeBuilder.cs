// ==============================================================================
// 文件: LauncherThemeBuilder.cs
// 命名空间: BlueRandom.Modules.Initializer
// 作用: 启动器主题构建子模块。
//       负责启动画面的全部准备工作：自行从磁盘或程序集嵌入资源加载立绘与 Logo、
//       从立绘中提取视觉主导色、派生出整套配色，最终产出 LauncherTheme。
//
// 架构约束：
//       本模块属于 Initializer，必须自给自足——不向 ResourceProvider 等其它模块
//       索取图片或配色。Initializer 的职责是准备好一切并交给视图，而不是反向依赖。
// ==============================================================================

using System;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace BlueRandom.Modules.Initializer;

/// <summary>
/// 启动器主题构建器：加载素材、提取主导色并派生配色。
/// </summary>
public static class LauncherThemeBuilder
{
    /// <summary>启动器背景立绘文件名。</summary>
    public const string ArtworkFileName = "launcher.png";

    /// <summary>应用 Logo 文件名（缺失时回退图标）。</summary>
    public const string LogoFileName = "BlueRandom.png";

    /// <summary>应用图标文件名（Logo 缺失时的兜底）。</summary>
    public const string IconFileName = "app.ico";

    /// <summary>
    /// 构建完整的启动器主题。
    /// 任何素材加载或配色计算失败都不会抛出，而是逐级降级为兜底主题。
    /// </summary>
    /// <param name="baseDir">应用程序基准目录。</param>
    /// <param name="codename">版本代号。</param>
    /// <returns>可直接交给启动视图呈现的主题数据包。</returns>
    public static LauncherTheme Build(string baseDir, string codename)
    {
        try
        {
            BitmapSource? artwork = LoadImage(baseDir, ArtworkFileName);
            BitmapSource? logo = LoadImage(baseDir, LogoFileName) ?? LoadImage(baseDir, IconFileName);

            Color accent = ExtractThemeColor(artwork);
            return LauncherTheme.BuildFromAccent(accent, artwork, logo, codename);
        }
        catch (Exception ex)
        {
            AppLogger.Warn("Initializer", $"构建启动器主题失败，使用兜底配色: {ex.Message}");
            return LauncherTheme.CreateFallback();
        }
    }

    // ========================================================================
    //  素材加载（自给自足：磁盘优先，回退程序集嵌入资源）
    // ========================================================================

    /// <summary>
    /// 加载并冻结单张图片：优先本地发布/源码目录，缺失时回退程序集嵌入资源。
    /// </summary>
    /// <param name="baseDir">应用程序基准目录。</param>
    /// <param name="fileName">图片文件名。</param>
    /// <returns>已冻结的位图；两处均缺失或解码失败时返回 null。</returns>
    public static BitmapSource? LoadImage(string baseDir, string fileName)
    {
        try
        {
            string path = Path.Combine(baseDir, "Resources", "image", fileName);
            if (!File.Exists(path))
            {
                string devPath = Path.GetFullPath(
                    Path.Combine(baseDir, "..", "..", "..", "..", "Resources", "image", fileName));
                if (File.Exists(devPath)) path = devPath;
            }

            if (File.Exists(path)) return DecodeFromUri(path);
            return DecodeFromEmbedded(fileName);
        }
        catch (Exception ex)
        {
            AppLogger.Warn("Initializer", $"加载启动器素材失败 [{fileName}]: {ex.Message}");
            return null;
        }
    }

    private static BitmapSource DecodeFromUri(string path)
    {
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.UriSource = new Uri(Path.GetFullPath(path));
        bitmap.EndInit();
        bitmap.Freeze();
        return bitmap;
    }

    private static BitmapSource? DecodeFromEmbedded(string fileName)
    {
        var asm = typeof(LauncherThemeBuilder).Assembly;
        using var stream = asm.GetManifestResourceStream($"Resources.image.{fileName}")
                           ?? asm.GetManifestResourceStream($"Resources.image\\{fileName}");
        if (stream == null) return null;

        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.StreamSource = stream;
        bitmap.EndInit();
        bitmap.Freeze();
        return bitmap;
    }

    // ========================================================================
    //  主导色提取
    // ========================================================================

    /// <summary>
    /// 从位图中提取视觉主导色。
    /// <para>
    /// 算法：按色相分 36 桶统计直方图，仅纳入「不透明、非纯黑/纯白、足够饱和」的像素，
    /// 并以饱和度加权（越鲜艳越能代表视觉印象）。取权重最高的色相桶，
    /// 再对该桶像素求平均并规范到适合作为强调色的饱和度与亮度区间。
    /// </para>
    /// </summary>
    /// <param name="source">源位图。</param>
    /// <returns>提取出的强调色；位图无效或全为灰白时返回兜底色。</returns>
    public static Color ExtractThemeColor(BitmapSource? source)
    {
        if (source == null || source.PixelWidth <= 0 || source.PixelHeight <= 0)
        {
            return LauncherTheme.FallbackAccent;
        }

        BitmapSource converted;
        try
        {
            converted = source.Format == PixelFormats.Bgra32
                ? source
                : new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        }
        catch
        {
            return LauncherTheme.FallbackAccent;
        }

        int w = converted.PixelWidth;
        int h = converted.PixelHeight;
        int stride = w * 4;
        byte[] buffer;
        try
        {
            buffer = new byte[stride * h];
            converted.CopyPixels(buffer, stride, 0);
        }
        catch
        {
            return LauncherTheme.FallbackAccent;
        }

        // 目标采样点约 2 万个，兼顾精度与耗时
        int step = Math.Max(1, (int)Math.Sqrt((double)w * h / 20000.0));

        const int Buckets = 36;
        var weight = new long[Buckets];
        var count = new long[Buckets];
        var hSum = new double[Buckets];
        var sSum = new double[Buckets];
        var lSum = new double[Buckets];

        for (int y = 0; y < h; y += step)
        {
            int rowOffset = y * stride;
            for (int x = 0; x < w; x += step)
            {
                int i = rowOffset + x * 4;
                byte b = buffer[i];
                byte g = buffer[i + 1];
                byte r = buffer[i + 2];
                byte a = buffer[i + 3];
                if (a < 140) continue;

                RgbToHsl(r, g, b, out double hue, out double sat, out double lum);
                // 排除描边纯黑、纯白与低饱和灰白
                if (lum < 0.12 || lum > 0.92) continue;
                if (sat < 0.28) continue;

                int bucket = (int)(hue / (360.0 / Buckets));
                if (bucket < 0) bucket = 0;
                if (bucket >= Buckets) bucket = Buckets - 1;

                // 饱和度加权：越鲜艳越能代表视觉主导印象
                weight[bucket] += (long)((0.3 + sat) * 100);
                count[bucket]++;
                hSum[bucket] += hue;
                sSum[bucket] += sat;
                lSum[bucket] += lum;
            }
        }

        int best = -1;
        long bestWeight = 0;
        for (int i = 0; i < Buckets; i++)
        {
            if (count[i] > 0 && weight[i] > bestWeight)
            {
                bestWeight = weight[i];
                best = i;
            }
        }

        if (best < 0) return LauncherTheme.FallbackAccent;

        double avgHue = hSum[best] / count[best];
        double avgSat = sSum[best] / count[best];
        double avgLum = lSum[best] / count[best];

        // 规范到适合作为强调色的区间：足够鲜艳、亮度居中，避免过暗或过亮
        avgSat = Math.Clamp(avgSat, 0.50, 0.82);
        avgLum = Math.Clamp(avgLum, 0.46, 0.60);

        return HslToRgb(avgHue, avgSat, avgLum);
    }

    // ========================================================================
    //  颜色派生
    // ========================================================================

    /// <summary>按比例提亮颜色（向白色混合）。</summary>
    public static Color Lighten(Color c, double amount)
    {
        amount = Math.Clamp(amount, 0, 1);
        return Color.FromRgb(
            (byte)Math.Round(c.R + (255 - c.R) * amount),
            (byte)Math.Round(c.G + (255 - c.G) * amount),
            (byte)Math.Round(c.B + (255 - c.B) * amount));
    }

    /// <summary>按比例压暗颜色（向黑色混合）。</summary>
    public static Color Darken(Color c, double amount)
    {
        amount = Math.Clamp(amount, 0, 1);
        return Color.FromRgb(
            (byte)Math.Round(c.R * (1 - amount)),
            (byte)Math.Round(c.G * (1 - amount)),
            (byte)Math.Round(c.B * (1 - amount)));
    }

    /// <summary>将 target 按比例混合到 baseColor 之上（ratio=0 为 base，1 为 target）。</summary>
    public static Color Mix(Color baseColor, Color target, double ratio)
    {
        ratio = Math.Clamp(ratio, 0, 1);
        return Color.FromRgb(
            (byte)Math.Round(baseColor.R + (target.R - baseColor.R) * ratio),
            (byte)Math.Round(baseColor.G + (target.G - baseColor.G) * ratio),
            (byte)Math.Round(baseColor.B + (target.B - baseColor.B) * ratio));
    }

    /// <summary>给颜色叠加指定 Alpha 通道。</summary>
    public static Color WithAlpha(Color c, byte alpha)
    {
        return Color.FromArgb(alpha, c.R, c.G, c.B);
    }

    // ========================================================================
    //  HSL 转换
    // ========================================================================

    /// <summary>RGB(0-255) → HSL（H:0-360, S:0-1, L:0-1）。</summary>
    public static void RgbToHsl(byte r, byte g, byte b, out double h, out double s, out double l)
    {
        double rd = r / 255.0, gd = g / 255.0, bd = b / 255.0;
        double max = Math.Max(rd, Math.Max(gd, bd));
        double min = Math.Min(rd, Math.Min(gd, bd));
        double delta = max - min;

        l = (max + min) / 2.0;

        if (delta < 1e-6)
        {
            h = 0;
            s = 0;
            return;
        }

        s = l > 0.5 ? delta / (2.0 - max - min) : delta / (max + min);

        if (max == rd) h = (gd - bd) / delta + (gd < bd ? 6 : 0);
        else if (max == gd) h = (bd - rd) / delta + 2;
        else h = (rd - gd) / delta + 4;

        h *= 60.0;
    }

    /// <summary>HSL(H:0-360, S:0-1, L:0-1) → RGB。</summary>
    public static Color HslToRgb(double h, double s, double l)
    {
        h = ((h % 360) + 360) % 360;
        s = Math.Clamp(s, 0, 1);
        l = Math.Clamp(l, 0, 1);

        if (s < 1e-6)
        {
            byte v = (byte)Math.Round(l * 255);
            return Color.FromRgb(v, v, v);
        }

        double c = (1 - Math.Abs(2 * l - 1)) * s;
        double x = c * (1 - Math.Abs((h / 60.0) % 2 - 1));
        double m = l - c / 2.0;

        double rd, gd, bd;
        if (h < 60) { rd = c; gd = x; bd = 0; }
        else if (h < 120) { rd = x; gd = c; bd = 0; }
        else if (h < 180) { rd = 0; gd = c; bd = x; }
        else if (h < 240) { rd = 0; gd = x; bd = c; }
        else if (h < 300) { rd = x; gd = 0; bd = c; }
        else { rd = c; gd = 0; bd = x; }

        return Color.FromRgb(
            (byte)Math.Round((rd + m) * 255),
            (byte)Math.Round((gd + m) * 255),
            (byte)Math.Round((bd + m) * 255));
    }
}
