// ============================================================================
//  File: SplashWindow.xaml.cs
//  Project: BlueRandom (WPF Native)
//  Description:
//    软件启动加载器过渡窗体 (Splash Window)。
//
//  Responsibilities:
//    1. 纯渲染：消费 Initializer 传入的 LauncherTheme（立绘 / Logo / 配色），
//       不再自行加载资源或计算主题色；
//    2. 背景立绘呈现：右侧满高、整体半透明、右显左隐的虚化过渡；
//    3. 阶段进度与微交互：0% - 100% 平滑进度条动画（CubicEase）与各阶段状态文案；
//    4. 异常阻塞反馈：关键初始化失败时高亮错误警报并衔接故障恢复弹窗；
//    5. 优雅退场：Stage 5 就绪后执行 FadeOutStoryboard 渐变退场并销毁自身。
//
//  分层职责：
//    Initializer（LauncherThemeBuilder）负责「准备什么」——
//    素材加载、主导色提取、配色派生；
//    本窗口只负责「怎么画」——把主题数据映射到可视元素。
// ============================================================================

using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace BlueRandom.Views.Splash;

/// <summary>
/// 软件启动加载器过渡窗体。
/// </summary>
public partial class SplashWindow : Window
{
    private const double MaxBarWidth = 340.0;

    /// <summary>背景立绘可见比例：仅显示图片上部 60%，底部 40% 裁切。</summary>
    private const double VisibleFraction = 0.6;

    /// <summary>窗体展示所用的主题数据（由 Initializer 构建后注入）。</summary>
    private LauncherTheme _theme = LauncherTheme.CreateFallback();

    /// <summary>窗体是否已完成首次加载布局。</summary>
    private bool _isLoaded;

    /// <summary>
    /// 初始化启动窗口实例并订阅 Loaded 事件。
    /// </summary>
    public SplashWindow()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    /// <summary>
    /// 注入由 Initializer 构建好的启动器主题。
    /// 若窗体已完成加载，则立即重绘；否则留待 <see cref="OnLoaded"/> 统一渲染。
    /// </summary>
    /// <param name="theme">启动器主题数据包。</param>
    public void ApplyTheme(LauncherTheme theme)
    {
        _theme = theme ?? LauncherTheme.CreateFallback();
        if (_isLoaded) RenderTheme();
    }

    /// <summary>
    /// 窗体加载完成后将主题映射到视图，并启动淡入进场动效。
    /// </summary>
    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _isLoaded = true;
        RenderTheme();

        // 播放淡入动画
        if (Resources["FadeInStoryboard"] is Storyboard sb)
        {
            sb.Begin(this);
        }
    }

    /// <summary>
    /// 将主题数据映射到视图：立绘、配色、版本代号与 Logo。
    /// 可重复调用（主题注入可能晚于窗体加载）。
    /// </summary>
    private void RenderTheme()
    {
        // 1. 立绘与配色
        ArtImage.Source = _theme.Artwork;
        RenderThemeColors();
        LayoutArtImage();

        // 2. 版本代号
        TxtCodename.Text = string.IsNullOrEmpty(_theme.Codename) ? AppVersion.Codename : _theme.Codename;

        // 3. Logo 与窗口图标
        if (_theme.Logo != null)
        {
            LogoImage.Source = _theme.Logo;
            Icon = _theme.Logo;
        }
    }

    /// <summary>
    /// 背景立绘布局：只保留图片上部 60%，底部 40% 溢出后被 ArtHost 裁切。
    /// 因此图片实际绘制高度 = 可见高度 / 0.6，宽度按原始比例换算，顶部对齐。
    /// </summary>
    private void LayoutArtImage()
    {
        if (ArtImage.Source is not System.Windows.Media.Imaging.BitmapSource bmp) return;
        if (bmp.PixelWidth <= 0 || bmp.PixelHeight <= 0) return;

        // 可见高度：底板内容区高度（扣除外边框厚度）
        double visibleHeight = BaseBoard.ActualHeight;
        if (visibleHeight <= 0) visibleHeight = ActualHeight - 24;
        if (visibleHeight <= 0) return;

        // 仅显示上部 60%：整图需放大，使上半部分刚好填满可见高度
        double drawHeight = visibleHeight / VisibleFraction;
        double scale = drawHeight / bmp.PixelHeight;
        ArtImage.Height = drawHeight;
        ArtImage.Width = bmp.PixelWidth * scale;
    }

    /// <summary>窗体尺寸变化时重算背景立绘，保证始终满高。</summary>
    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        LayoutArtImage();
    }

    /// <summary>
    /// 把主题配色映射到启动器的各可视元素。
    /// 颜色本身已由 Initializer 侧派生完毕，此处只做赋值。
    /// </summary>
    private void RenderThemeColors()
    {
        // 底板：背景微染 + 主题色边框
        BaseBoard.Background = Brush(_theme.SurfaceTint);
        BaseBoard.BorderBrush = Brush(_theme.Accent);

        // 阴影
        ShadowEffect.Color = _theme.AccentDeep;

        // 顶部版本徽标
        CodenameBadge.Background = Brush(_theme.BadgeFill);
        CodenameBadge.BorderBrush = Brush(_theme.BadgeBorder);
        TxtCodename.Foreground = Brush(_theme.Accent);

        // 状态文案 / 进度条 / 百分比
        StatusText.Foreground = Brush(_theme.Accent);
        ProgressBarFill.Background = Brush(_theme.Accent);
        ProgressTrack.Background = Brush(_theme.TrackTint);
        ProgressGlow.Color = _theme.Accent;

        // 右侧氛围光晕：自左向右以主题色淡淡渗透，衬托立绘并让其与底板自然融合
        var aura = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 0)
        };
        aura.GradientStops.Add(new GradientStop(WithAlpha(_theme.Accent, 0x00), 0.00));
        aura.GradientStops.Add(new GradientStop(WithAlpha(_theme.Accent, 0x00), 0.50));
        aura.GradientStops.Add(new GradientStop(_theme.AuraTint, 1.00));
        aura.Freeze();
        TintOverlay.Background = aura;
    }

    private static SolidColorBrush Brush(Color c)
    {
        var brush = new SolidColorBrush(c);
        brush.Freeze();
        return brush;
    }

    private static Color WithAlpha(Color c, byte alpha) => Color.FromArgb(alpha, c.R, c.G, c.B);

    /// <summary>
    /// 更新启动进度与当前阶段文案（线程安全，内部调度到 UI 线程）。
    /// </summary>
    /// <param name="percent">0 到 100 之间的进度百分比数值。</param>
    /// <param name="statusText">当前阶段操作描述文案。</param>
    public void UpdateProgress(double percent, string statusText)
    {
        Dispatcher.Invoke(() =>
        {
            percent = Math.Clamp(percent, 0.0, 100.0);
            StatusText.Text = statusText;
            PercentText.Text = $"{(int)percent}%";

            double targetWidth = (percent / 100.0) * MaxBarWidth;

            // 平滑推进进度条宽度
            var anim = new DoubleAnimation
            {
                To = targetWidth,
                Duration = TimeSpan.FromMilliseconds(220),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            ProgressBarFill.BeginAnimation(WidthProperty, anim);
        });
    }

    /// <summary>
    /// 触发错误状态高亮展示（将提示文字置为绯红色）。
    /// </summary>
    /// <param name="errorText">异常或错误提示文案。</param>
    public void SetErrorState(string errorText)
    {
        Dispatcher.Invoke(() =>
        {
            StatusText.Foreground = Brushes.Crimson;
            StatusText.Text = errorText;
        });
    }

    /// <summary>
    /// 异步执行淡出故事板动效 (FadeOutStoryboard) 并在动效完成后关闭与销毁启动窗口。
    /// </summary>
    /// <returns>等待退场动效执行完毕的异步 Task。</returns>
    public async Task FadeOutAndCloseAsync()
    {
        var tcs = new TaskCompletionSource();
        Dispatcher.Invoke(() =>
        {
            if (Resources["FadeOutStoryboard"] is Storyboard sb)
            {
                sb.Completed += (_, _) =>
                {
                    Close();
                    tcs.TrySetResult();
                };
                sb.Begin(this);
            }
            else
            {
                Close();
                tcs.TrySetResult();
            }
        });

        await tcs.Task;
    }
}
