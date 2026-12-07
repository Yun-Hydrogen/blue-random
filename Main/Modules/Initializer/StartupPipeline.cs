// ============================================================================
//  File: StartupPipeline.cs
//  Project: BlueRandom (WPF Native)
//  Description:
//    软件启动状态机流水线 (Startup Pipeline)。
//
//  Pipeline Execution Sequence:
//    Stage 0 (0% - 10%): 引导与日志
//      - 初始化 AppLogger 落盘与多级色彩控制台；
//    Stage 1 (15% - 35%): 权限仲裁与提权自愈
//      - 预读轻量配置，校验管理员 (RequireAdminOnLaunch) 与 UIAccess (uiaccess.dll) 状态；
//      - 执行防死循环环路检测，若需要提权则自拉起并安全退出当前父进程；
//    Stage 2 (40% - 70%): 配置装载与协议迁移
//      - 校验主配置文件，若协议不符执行自动双向迁移并通知用户；
//      - 检验并同步班级列表 (ClassManagerService) 与花名册；若损坏提供降级恢复对话框；
//    Stage 3 (75% - 80%): 素材全内存加载与预热
//      - 调用 ResourceCache.Preload 加载私有字体、高分信封位图与音频流；
//    Stage 4 (80% - 95%): 核心调度器与总线挂载
//      - 启动 IpcBroker 订阅中枢与 BackendScheduler 守护任务；
//      - 通过 WindowManager 唤醒各独立 STA 线程与 WebView2 ApplicationIdle 预热；
//    Stage 5 (95% - 100%): 完成过渡
//      - 进度推进至 100%，触发 Splash 渐变离场，控制权无缝交还核心桌面总线。
// ============================================================================

using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;

namespace BlueRandom.Modules.Initializer;

/// <summary>
/// 软件启动流水线 (Startup Pipeline)。
/// 严格执行 Stage 0 至 Stage 5 的原子初始化与自愈校验。
/// </summary>
public static class StartupPipeline
{
    /// <summary>
    /// 异步驱动六阶段启动流水线，实时调度推进启动窗口的进度条并移交主控权。
    /// </summary>
    /// <param name="splash">启动动画宿主窗口实例。</param>
    /// <param name="args">应用程序命令行入参（用于提权环路判定）。</param>
    /// <returns>若成功完成启动返回 true；若触发提权或用户取消则返回 false。</returns>
    public static async Task<bool> RunAsync(SplashWindow splash, string[] args)
    {
        string baseDir = AppDomain.CurrentDomain.BaseDirectory;

        // 防御性复检：正常情况下 App.OnStartup 已完成门禁，此处应始终成功。
        // 若失败，必须先解除启动器置顶，否则 MessageBox 会被 Topmost 窗口遮挡导致"卡死"假象。
        if (!YamlConfigService.TryEnsureUserDataDir(out string userDataDir, out string dirError))
        {
            splash.Topmost = false;
            MessageBox.Show(
                splash,
                $"数据目录不可写，无法继续运行。\n\n路径：{userDataDir}\n原因：{dirError}",
                "启动错误 - Blue Random",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            return false;
        }

        // -------------------------------------------------------------
        // Stage 0: 启动 (0% -> 10%)
        // -------------------------------------------------------------
        splash.UpdateProgress(5, "正在初始化蔚蓝点名...");
        AppLogger.Initialize(userDataDir);
        AppLogger.Info("Pipeline", $"Blue Random 启动，运行基目录: {baseDir}");

        // 启动器主题由 Initializer 自行构建（加载立绘、提取主导色、派生配色），
        // 视图层只消费结果，不向其它模块索取任何素材。
        // 放在日志初始化之后，确保素材加载或提色失败时能被记录。
        splash.ApplyTheme(LauncherThemeBuilder.Build(baseDir, AppVersion.Codename));

        await Task.Delay(180); // 平滑视觉过渡
        splash.UpdateProgress(10, "初始化应用程序结束");

        // -------------------------------------------------------------
        // Stage 1: 权限 (15% -> 35%)
        // -------------------------------------------------------------
        splash.UpdateProgress(15, "正在检查系统运行权限...");
        await Task.Delay(150);

        // 先预读轻量配置以判断是否开启了提权开关（不触发写回迁移）
        bool requireAdmin = false;
        bool requireUiAccess = false;
        try
        {
            string cfgPath = YamlConfigService.GetConfigFilePath();
            if (File.Exists(cfgPath))
            {
                var tempCfg = YamlConfigService.LoadConfig(autoMigrate: false);
                requireUiAccess = tempCfg.Admin.UiAccessEnabled;
                requireAdmin = tempCfg.Admin.RequireAdminOnLaunch || requireUiAccess;
                AppLogger.Info("Pipeline", $"权限配置判定: requireAdmin={requireAdmin}, requireUiAccess={requireUiAccess} ({cfgPath})");
            }
        }
        catch
        {
            // 忽略临时异常，留待 Stage 2 完整处理
        }

        // 1. 管理员提权检查 (UIAccess 必须依赖管理员权限前置，若开启 UIA 也一并申请管理员)
        if (WindowsSystemService.HandleAdminElevation(args, requireAdmin || requireUiAccess))
        {
            AppLogger.Info("Pipeline", "已发起管理员提权重启尝试");
            splash.UpdateProgress(20, "正在以管理员权限重启应用...");
            Application.Current.Shutdown();
            return false;
        }

        splash.UpdateProgress(25, "正在校验 UIAccess 置顶权限...");
        await Task.Delay(150);

        // 2. UIAccess 提权检查
        if (WindowsSystemService.HandleUiAccessElevation(args, requireUiAccess))
        {
            splash.UpdateProgress(30, "正在以 UIAccess 权限重启应用...");
            AppLogger.Info("Pipeline", "已发起 UIAccess 提权，当前启动器进程即将退出");
            Application.Current.Shutdown();
            return false;
        }

        splash.UpdateProgress(35, "系统权限验证完成");

        // -------------------------------------------------------------
        // Stage 2: 配置 (40% -> 55%)
        // -------------------------------------------------------------
        splash.UpdateProgress(40, "正在校验配置协议与名单数据...");
        await Task.Delay(150);

        try
        {
            YamlConfigService.EnsureConfigFileExists();

            // 若检测到配置协议版本不同，Initializer 自动进入协议变更迁移并提示用户
            if (YamlConfigService.IsProtocolMigrationNeeded())
            {
                splash.UpdateProgress(45, $"检测到配置协议变更，正在自动迁移至 [{AppVersion.Codename}]...");
                await Task.Delay(250);
            }

            var config = YamlConfigService.LoadConfig(autoMigrate: true);
            ConfigCache.Current = config;
            AppLogger.Info("Pipeline", $"配置已成功注入 ConfigCache (协议代号: {config.ProtocolVersion})，候选学生数: {config.StudentList.Count}");
            ClassManagerService.EnsureInitialized(ConfigCache.Current);
            AppLogger.Info("Pipeline", $"配置与班级数据已成功装载，候选学生数: {ConfigCache.Current.StudentList.Count}，当前班级: {ConfigCache.Current.ActiveClassId}");

            // 检查相同用途自定义资源，默认只保留最新一个并装载
            splash.UpdateProgress(50, "正在检查并整理多媒体自定义资源...");
            await Task.Delay(100);
            CustomsStore.ConsolidateAndBindLatestResources(ConfigCache.Current);

            splash.UpdateProgress(55, "配置文件初始化完成！");
        }
        catch (Exception ex)
        {
            splash.SetErrorState("配置文件损坏，无法解析！");
            AppLogger.Error("Pipeline", "主配置文件损坏", ex);

            var result = MessageBox.Show(
                "检测到 config.yaml 格式存在严重损坏，是否还原为默认配置并继续运行？\n（选“否”将退出程序以手动修复）",
                "配置解析错误 - Blue Random",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (result == MessageBoxResult.Yes)
            {
                YamlConfigService.WriteDefaultConfig(YamlConfigService.GetConfigFilePath());
                ConfigCache.Current = YamlConfigService.LoadConfig();
                ClassManagerService.EnsureInitialized(ConfigCache.Current);
                AppLogger.Info("Pipeline", "用户已选择重置为默认配置模板");
            }
            else
            {
                Application.Current.Shutdown();
                return false;
            }
        }

        splash.UpdateProgress(70, "配置与名单装载就绪");

        // -------------------------------------------------------------
        // Stage 3: 资源 (75% -> 80%)
        // -------------------------------------------------------------
        splash.UpdateProgress(75, "正在预载入美术资源与字体...");
        await Task.Run(() => ResourceCache.Preload(baseDir));
        await Task.Delay(150);
        splash.UpdateProgress(80, "核心素材预热完成");

        // -------------------------------------------------------------
        // Stage 4: 派发 (80% -> 95%)
        // -------------------------------------------------------------
        splash.UpdateProgress(85, "正在启动核心调度器与总线...");
        IpcBroker.Initialize();
        BackendScheduler.Initialize();
        await Task.Delay(120);

        splash.UpdateProgress(88, "正在启动独立音频服务...");
        AudioEngine.Initialize();

        splash.UpdateProgress(90, "正在唤醒各模块独立 UI 线程...");
        WindowManager.InitializeAllThreads();
        await Task.Delay(150);
        splash.UpdateProgress(95, "系统组件已挂载");

        // -------------------------------------------------------------
        // Stage 5: 就绪 (95% -> 100%)
        // -------------------------------------------------------------
        splash.UpdateProgress(100, "欢迎回来，老师！");
        await Task.Delay(500);

        // 退出 Splash 窗口
        await splash.FadeOutAndCloseAsync();
        AppLogger.Info("Pipeline", "启动加载器完成使命，控制权已移交核心总线");
        return true;
    }
}
