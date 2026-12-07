<center>
<img src='/Resources/image/BlueRandom.png'>

# Blue Random | 蔚蓝点名
</center>

------

## 项目简介 ✨

蔚蓝点名 灵感来源于 **《蔚蓝档案(Blue Archive)》** 的学生招募动画，是用于课堂教学的现代化随机点名工具。悬浮按钮常驻桌面，一键触发抽取动画，有趣的招募动画为枯燥的课堂教学添加乐趣。

## 功能特性 🎯
- 🪟 悬浮按钮快速抽取
- ✉️ ~~不那么~~仿《蔚蓝档案》的招募动画
- 📌 结果暂留浮窗：抽取结束后在屏幕右上角滑入保留上一轮结果，支持自定义外观、滑入/滑出动画与自动关闭进度条，可随时关闭
- 👥 纯领域加权无偏抽卡引擎（支持轮盘赌与 Efraimidis-Spirakis 加权无放回抽样）, 允许/禁止重复抽取开关
- 📋 快捷多班级名单与权重管理
- ⚙️ 现代化 UI (Powered by [RizUI](https://github.com/Yun-Hydrogen/riz-ui) & WebView2)
- 🔝 UIAccess 置顶增强 (Powered by [RunUIAccess](https://github.com/shc0743/RunUIAccess))
- 🔒 安全密码锁，防止误改配置

## 快速开箱 📦

- 前往 [GitHub Releases](https://github.com/Yun-Hydrogen/blue-random/releases) 下载最新正式版，或在 [GitHub Actions](https://github.com/Yun-Hydrogen/blue-random/actions) 获取开发构建。
- 解压后运行可执行文件，在系统托盘找到 Blue Random 图标。
- 右键托盘图标 → **配置**，进入配置面板。
- 在"名单管理"Tab 导入学生名单（txt/csv 或手动输入），调整权重与班级。
- 在"悬浮按钮"Tab 自定义按钮外观、默认抽取人数（1-10 人）、图标和边框颜色。
- 在"结果浮窗"Tab 设置抽取动画的外观；上传自定义**抽取音效**与**背景音乐**；开启**结果暂留浮窗**。
- 在"高级设置"Tab 管理开机自启、置顶权限、管理员密码保护等选项。
- 一切就绪，开始使用~~抽卡~~吧！

> **数据目录**：所有配置、班级名单、自定义资源与日志均存放于**程序运行目录**下的 `.blue random` 文件夹（启动时会校验该目录可写）。从旧版本（`%UserProfile%\.blue random`）升级的用户，可在"高级设置 → 配置管理 → 从旧配置迁移"一键迁移。

## For Dev - 项目结构 📁

```
├── agents/                   模块与页面技术文档与开发约定
├── Main/                     .NET 10 C# 宿主
│   ├── Views/                纯渲染视图（XAML + 布局 / 动画 / 绘制）
│   │   ├── ConfigPanel/      配置面板窗口宿主
│   │   ├── FloatingButton/   悬浮按钮窗口
│   │   ├── ResultWindow/     DComp 结果演播窗
│   │   ├── LastResultWindow/ 结果暂留浮窗
│   │   └── Splash/           启动器窗口
│   └── Modules/              功能模块
│       ├── Initializer/      启动流水线与系统特权
│       ├── WebUIBridger/     WebView2 宿主与 NativeBridge
│       ├── AudioProvider/    独立音频服务（音效 / BGM / 点击音）
│       ├── RandomProvider/   抽卡算法、调度器与名单管理
│       ├── ConfigProvider/   YAML 配置、缓存与安全凭据
│       ├── ResourceProvider/ 资源缓存与自定义资源
│       ├── ApiBridge/        IPC 通道与更新检查
│       ├── WindowsManager/   多 STA 窗口调度、托盘与视图控制器
│       └── Common/           日志与版本信息
├── WebUI/
│   ├── ConfigPanel/          Vue 3 配置面板 (Vite 构建到 WebUI/dist)
│   ├── dist/                 前端构建产物（编译时内嵌）
│   ├── package.json          前端依赖与构建脚本
│   └── vite.config.js        Vite 构建配置
├── Resources/                静态资源（图片、音效、字体）
├── Tests/BlueRandom.Tests/   xUnit 自动化单元测试套件
├── Scripts/                  构建 / 测试 / 发布 / 清理脚本
├── third_party/              第三方依赖 (RunUIAccess 等)
├── package.json              版本号、版本代号与脚本入口
└── BlueRandom.sln            .NET 解决方案
```

## 贡献 🤝

欢迎提交 Issue 和 PR！
- **Bug 或建议**：请先在 Issue 中描述复现步骤与期望行为
- **新功能**：建议先开 Issue 讨论方向与实现
- **代码提交**：保持风格一致，必要时补充截图/录屏


## 说明 🧠

- **本项目已全面用C#重构，架构进行了大幅度调整，难免有许多不完善之处，欢迎指正与贡献改进。**
- **本项目采用了部分第三方美术资源，项目作者并没有获得授权，如造成侵权请联系删除。**
- **作者刚入手C#开发，除自己规划架构外大部分代码靠AI实现，如有问题欢迎批评指正**

## 许可证 📄

- 除项目 **/Resources/** 下的图片和音效资源，项目使用 **AGPLv3** 许可证。
- 项目 **/Resources/** 下的图片和音效资源由各自版权方所有，使用时请注意授权和范围。
- 背景音乐与抽取音效为版权资源，**不随仓库分发**；请用户自行准备，上传后存储于本地 customs/ 目录。
- UiAccess.dll 来自 [RunUIAccess](https://github.com/shc0743/RunUIAccess)，使用 MIT 协议 [License](/third_party/RunUIAccess-MIT.txt)

## 第三方资源版权归属

```
Resources
  ├─fonts
  │    ├─UI.ttf 南西新圆体 IPA Font License
  │      
  ├─image
  │   ├─app.ico 
  │   ├─Arona_Empty.png   Blue Archive 游戏内UI资源 版权归其所有方
  │   ├─BlueRandom.png
  │   ├─launcher.png      Blue Archive 游戏内立绘资源 版权归其所有方（启动器背景）
  │   ├─Letter_Rainbow.png        Blue Archive 游戏内UI资源 版权归其所有方
  │   ├─Letter_Gold.png        Blue Archive 游戏内UI资源 版权归其所有方
  │   ├─Letter_Blue.png        Blue Archive 游戏内UI资源 版权归其所有方
  │   ├─tray.png
  │      
  └─sound
      ├─button_click.wav  Blue Archive 游戏内音效 版权归其所有方

                            
```
非常感谢这些资源的作者们！部分资源可能有些疏漏未在上方体现，欢迎提交Issue改正！

## 感谢 💕

- 《蔚蓝档案(Blue Archive)》游戏提供的灵感：
  [国服 《蔚蓝档案》](https://bluearchive-cn.com/)
  [国际服 Blue Archive](https://bluearchive.nexon.com/home)

- 抽取背景音乐 **KARUT** 的 **《Connected Sky》**

- [RunUIAccess](https://github.com/shc0743/RunUIAccess)
- [RizUI](https://github.com/Yun-Hydrogen/riz-ui)

---
Code with 💗 and AI by HydrogenRua-萌氢P | 惠州一中算法AI社&智能信息社