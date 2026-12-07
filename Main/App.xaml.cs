// ==============================================================================
// 文件: App.xaml.cs
// 命名空间: BlueRandom
// 作用: WPF 应用程序入口宿主类，管理应用生命周期、顶层未捕获异常兜底，
//       并触发启动阶段前置资源准备（EarlyInit）与核心启动流水线（StartupPipeline）。
// ==============================================================================

using System;
using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace BlueRandom;

/// <summary>
/// 应用程序全局单例宿主，承载整个进程的 WPF 生命周期。
/// </summary>
public partial class App : Application
{
    /// <summary>
    /// 应用程序启动入口。
    /// 负责注册全局异常捕获钩子、执行阶段 -1 静态资源早熟加载（确保启动窗口无字体缺失闪烁），
    /// 展示纯原生启动屏幕（SplashWindow），并调度六阶段异步启动流水线。
    /// </summary>
    /// <param name="e">包含命令行参数的启动事件参数对象。</param>
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // 顶层兜底：任何未捕获异常都统一提示并终止进程，避免留下无主窗口的僵尸进程
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (s, args) =>
        {
            if (args.ExceptionObject is Exception ex)
            {
                AppLogger.Error("App", "全局未捕获异常", ex);
                WriteStartupErrorLog("AppDomain.UnhandledException", ex.Message);
            }
        };

        try
        {
            // 启动门禁：必须在任何窗口与资源初始化之前确认数据目录可写，
            // 否则 GetUserDataDir() 会在 EarlyInit / SplashWindow XAML 解析阶段抛异常导致静默卡死。
            if (!YamlConfigService.TryEnsureUserDataDir(out string dataDir, out string dirError))
            {
                ShowFatalStartupError(
                    $"数据目录不可写，无法继续运行。\n\n路径：{dataDir}\n原因：{dirError}\n\n请将程序移动到有写权限的目录，或以管理员身份运行。",
                    "启动错误 - Blue Random",
                    new IOException($"数据目录不可用：{dataDir}（{dirError}）"));
                Shutdown(1);
                return;
            }

            // 阶段 -1 极速硬加载：立即解压注册 UI.ttf 字体与应用 Logo，确保启动器窗口即刻拥有自定义字体与高清徽标
            ResourceCache.EarlyInit(AppDomain.CurrentDomain.BaseDirectory);

            // 独立 Demo：BLUERANDOM_DCOMP_FRW_DEMO=1 时跳过启动流水线，仅运行 DComp 结果窗（用于视觉验证）
            if (Environment.GetEnvironmentVariable("BLUERANDOM_DCOMP_FRW_DEMO") == "1")
            {
                ShutdownMode = ShutdownMode.OnExplicitShutdown;
                try { ResourceCache.Preload(AppDomain.CurrentDomain.BaseDirectory); } catch { }

                var demoThread = new System.Threading.Thread(() =>
                {
                    try
                    {
                        new BlueRandom.Views.ResultWindow.DCompResultWindow().Run();
                    }
                    catch (Exception ex)
                    {
                        AppLogger.Error("DCompDemo", "演示线程异常", ex);
                    }
                });
                demoThread.SetApartmentState(System.Threading.ApartmentState.STA);
                demoThread.IsBackground = false;
                demoThread.Start();
                return;
            }

            // 实例化原生启动器窗口
            var splash = new SplashWindow();
            splash.Show();

            // 启动 Stage 0 至 Stage 5 初始化流水线
            bool ok = await StartupPipeline.RunAsync(splash, e.Args);
            if (!ok)
            {
                AppLogger.Info("App", "启动流水线提前退出");
                WriteStartupErrorLog("StartupPipeline", "启动流水线提前退出（提权重启或启动门禁失败）");

                // 提权自愈路径已在流水线内调用 Shutdown()，此处不要重复关闭并覆盖退出码
                if (!Dispatcher.HasShutdownStarted && !Dispatcher.HasShutdownFinished)
                {
                    splash.Close();
                    Shutdown(1);
                }
                return;
            }

            AppLogger.Info("App", "应用主循环保持运行中");
        }
        catch (Exception ex)
        {
            ShowFatalStartupError(
                $"启动过程中发生未处理的异常，程序将退出。\n\n{ex.GetType().Name}: {ex.Message}",
                "启动错误 - Blue Random",
                ex);
            Shutdown(1);
        }
    }

    /// <summary>
    /// UI 线程未捕获异常统一出口：记录日志、提示用户并终止进程。
    /// </summary>
    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        AppLogger.Error("App", "UI 线程未捕获异常", e.Exception);
        WriteStartupErrorLog("DispatcherUnhandledException", e.Exception.ToString());

        try
        {
            MessageBox.Show(
                $"发生未处理的异常，程序将退出。\n\n{e.Exception.GetType().Name}: {e.Exception.Message}",
                "运行错误 - Blue Random",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        catch
        {
            // 提示失败时仍然退出，避免卡死
        }

        e.Handled = true;
        Shutdown(1);
    }

    /// <summary>
    /// 展示致命启动错误：写入临时日志 + 弹窗 + 在可用时关闭启动器。
    /// </summary>
    private void ShowFatalStartupError(string message, string title, Exception ex)
    {
        AppLogger.Error("App", message, ex);
        WriteStartupErrorLog(title, message + "\n" + ex);

        try
        {
            MessageBox.Show(message, title, MessageBoxButton.OK, MessageBoxImage.Error);
        }
        catch
        {
            // 极端情况下（无桌面会话）忽略弹窗失败
        }
    }

    /// <summary>
    /// 将启动失败信息追加写入 %TEMP%，确保数据目录不可写时用户仍能提供诊断日志。
    /// </summary>
    private static void WriteStartupErrorLog(string source, string detail)
    {
        try
        {
            string logPath = Path.Combine(Path.GetTempPath(), "BlueRandom-startup-error.log");
            string line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] [{source}] v{AppVersion.Version} ({AppVersion.Codename}) {detail}{Environment.NewLine}";
            File.AppendAllText(logPath, line);
        }
        catch
        {
            // 诊断日志失败不能影响退出流程
        }
    }
}
