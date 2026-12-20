# EVE BOX

EVE Online 多服配置管理工具 —— 配置同步、备份、配置方案，外加一整套聊天记录 / 模板 / 数据查询小工具。

## 项目简介

EVE BOX 是给 EVE Online 玩家用的桌面工具，C# / WinForms 写成，单文件发布、解压即用。

它主要解决一件事：**多个账号、多个角色、三个服务器之间的游戏配置怎么统一**。游戏把配置存在
`core_user_*.dat`（账号）和 `core_char_*.dat`（角色）里，手动统一要一个个文件复制；EVE BOX 把它变成一次点击，
顺带把备份、方案版本、聊天记录归档这些周边工作一起做了。

## 功能一览

### 主界面（左侧七个标签页）

| 标签页 | 能做什么 |
|---|---|
| 配置同步 | 自动定位所选服务器的配置文件夹，把最后修改的账号配置一键覆盖到其他账号 / 角色 |
| 备份管理 | 把当前配置备份到指定目录（默认 `桌面\EVE配置备份`），随时还原、清理历史备份 |
| 配置方案管理 | 把配置存成方案（方案文件夹与 `settings_Default` 平级），一键切换 / 更新 / 单独备份还原 / 移除 |
| 其他工具 | 七个子工具，见下方表格 |
| 使用说明 | 程序内置的使用手册 |
| 操作日志 | 所有操作的明细记录，出问题先看这里 |
| 更新 | 检查并下载新版本 |

左侧底部还有：夜间模式开关、全局舰船标签开关、三服在线状态实时显示。

### 其他工具（七项）

| 工具 | 说明 | 状态 |
|---|---|---|
| 查看聊天记录 | 扫描 `文档\EVE\logs\Chatlogs`，按 **角色 → 频道 → 时间段** 提取，合并成一条时间线生成 txt，并自动用记事本打开 | 可用 |
| 配置方案导入 | 把配置方案包（一个 char 文件 + 一个 user 文件）克隆替换到所选服务器的 `settings_Default`，替换后该服务器所有角色共用这套配置 | 可用 |
| 种菜模板导入 | 行星开发模板 → `文档\EVE\PlanetaryInteractionTemplates`（`*.json`） | 可用 |
| 装配方案导入 | 装配方案 → `文档\EVE\fittings`（`*.xml`） | 可用 |
| 总览模板导入 | 总览模板 → `文档\EVE\Overview`（`*.yaml`） | 可用 |
| 星系间距查询 | 输入星系名（支持拼音首字母模糊匹配），查询两个星系的直线距离 | 可用 |
| 舰载扫描 | — | 开发中 |

四个「导入」类工具是同一套做法：

- **内置模板**已经打包进主程序，首次运行自动释放到文档目录 `Documents\EVE\templates\<模块>\`，进面板即可看到、选中就能导入；
- 也可以用**自定义导入**，从任意位置选文件或文件夹；
- 执行前会检测 EVE 客户端，游戏运行中会提示先关闭。

## 快速开始

### 环境要求

- Windows 10 / 11
- 发布版是**单文件自包含**的，无需另外安装 .NET 运行时
- 已安装并能正常登录 EVE Online

### 使用

1. 从 [Gitee Releases](https://gitee.com/minisangel/EVEBox/releases) 或 [GitHub Releases](https://github.com/johngi666/EVEBox/releases) 下载最新版压缩包；
2. 解压后双击 `EVE BOX.exe`；
3. 首次运行选好所在服务器，程序会自动搜索游戏配置文件夹；找不到时按提示手动选择或全盘深度搜索。

### 典型流程：把一套配置推给所有角色

1. 只保留一个主账号客户端，把它调成你想要的样子，然后关掉它；
2. 打开 EVE BOX，在「配置同步」里确认服务器正确、配置文件夹已定位；
3. 先点「备份」，把当前配置存一份；
4. 点「快捷覆盖」，确认后完成 —— 所有账号 / 角色就都套用这套配置了。

> 覆盖操作不可逆，**请务必先备份**。

## 数据与文件位置

| 内容 | 位置 |
|---|---|
| 程序配置 | `evesync_config.json`（与程序同目录） |
| 备份目录 | 默认 `桌面\EVE配置备份`，可在配置文件里改 |
| 游戏配置 | `%LOCALAPPDATA%\CCP\EVE\...\settings_Default`（自动查找，也可手动指定） |
| 聊天记录 | `文档\EVE\logs\Chatlogs`（需在游戏内开启聊天记录保存） |
| 聊天记录导出 | 桌面，文件名 `角色名_起止日期.txt`；同名不覆盖，自动加 `(2)`、`(3)` |
| 内置模板 | 源码在 `OtherTools\<模块>\MoBan\`（模块如 `PlantingTemplate` / `FittingPlan` / `OverviewTemplate` / `ConfigSchemeImport`），编译时打包进 exe，首次运行释放到 `Documents\EVE\templates\<模块>\`；程序目录里的旧 `templates` 会自动送回收站 |

## 开发者指南

### 构建与测试

```bash
git clone https://gitee.com/minisangel/EVEBox.git
cd EVEBox
dotnet build --configuration Release
dotnet test
```

打包发布（单文件）：

```bash
dotnet publish -c Release
```

- 目标框架：`net8.0-windows`
- 发布配置：`PublishSingleFile` + `SelfContained` + `PublishReadyToRun`，输出到 `publish\`

### 项目结构

```
EVEBox/
├── App/                      程序壳与界面框架（主窗体、标题栏、左右侧面板、主题）
├── Common/                   通用支撑
│   ├── Config/               统一配置管理、服务器信息、角色缓存
│   ├── FolderLocator/        游戏配置文件夹查找与校验
│   ├── ServerStatus/         服务器在线状态
│   └── Shared/               通用弹窗、帮助文本、回收站删除等公共件
├── Features/                 业务功能
│   ├── ConfigSync/           配置同步（文件同步、字段映射、marshal 解析）
│   ├── Backup/               备份
│   ├── ConfigScheme/         配置方案
│   ├── ShipTags/             舰船标签
│   ├── Logging/              日志
│   └── Update/               更新
├── OtherTools/               其他工具
│   ├── TemplateImport/       模板导入公共框架（种菜 / 装配 / 总览共用）
│   ├── PlantingTemplate/     种菜模板导入
│   ├── FittingPlan/          装配方案导入
│   ├── OverviewTemplate/     总览模板导入
│   ├── ConfigSchemeImport/   配置方案导入
│   ├── ChatLog/              查看聊天记录
│   ├── SystemDistance/       星系间距查询（Data/ 为内置星系数据）
│   └── EveClientGuard.cs     EVE 客户端运行检测
├── tests/EVEBox.Tests/       单元测试（xUnit）
├── EVEBox.sln
└── EVEBox.csproj
```

### 命名约定

- **标识符一律用英文**：类型名、成员名、变量名、命名空间、文件名与目录名；
  文件名与类型名保持一致（如 `MainForm.cs` 对应 `MainForm`）；
- **注释、日志、界面文案、提交信息用中文**；
- 每个功能模块的**业务代码和它的界面代码放在同一个目录**下；
- 纯业务的判断逻辑抽到独立的 `*Core` 类里（如 `BackupCore`、`SyncCore`），
  不依赖 WinForms，便于写单元测试；
- 「模板」对应的目录与代码统一用 `Template`（历史上曾写作 `MoBan`，现已统一）。

## 更新日志

### v6.20（2026年12月16日）

- 备份管理新增「备注」列：单击单元格即可编辑，每条备份可单独备注，隐私模式下自动遮蔽
- 单个角色 / 账号的配置支持多次备份：同一文件可保留多份，按时间 + 备注区分，不再覆盖
- 备份管理的时间列改为显示到秒，方便区分同一角色的多次备份
- 还原带时间戳的单文件备份时，自动还原成游戏识别的原始文件名

### v6.19（2026年12月10日）

- 优化聊天记录清理：文件多时不再卡死界面，改为后台分批执行，带进度条、可随时取消
- 清理速度提升约 4 倍：每批 200 个文件一次提交，不再逐个调用系统接口
- 某批删除失败时自动拆开逐个重试，仍能定位具体是哪个文件、什么原因

### v6.18（2026年12月10日）

- 新增聊天记录清理：按角色勾选、保留最近 N 天，超期的日志文件送进回收站（可还原）
- 备份还原：还原单个角色的配置文件不再要求关闭 EVE 客户端，直接还原即可
- 修复整个文件夹备份还原时，选「否」实际没有取消的问题
- 单个配置文件被客户端占用时，提示改成可直接照做的中文说明

### v6.17（2026年10月21日）

- 新增隐私模式开关（标题栏右侧）：开启后用户/角色ID只显示前4位，用户备注与角色名全部遮蔽，适合截图录屏；功能不受限制，配置同步照常使用
- 隐私模式状态会记住，下次启动保持上次选择；只影响显示，不改动任何文件与配置数据
- 修复星系间距查询的拼音首字母检索：输入 jt、sbsj 等首字母匹配不到中文星系名的问题
- 修复「装配方案导入」「配置方案导入」的内置模板加载不出来（模板列表空白）
- 启动流程优化：去掉重复执行的操作，操作日志不再记录每次开机的过程噪音

### v6.16（2026年10月7日）

- 修复星系间距查询的拼音首字母检索：此前输入 jt、sbsj 等首字母匹配不到中文星系名，现已可正常检索
- 修复「装配方案导入」「配置方案导入」的内置模板加载不出来（模板列表空白）
- 启动流程优化：去掉重复执行的操作，操作日志不再记录每次开机的过程噪音
- 内置模板、星系数据在升级后会自动整理，不再残留旧目录

### v6.15（2026 年 9 月 28 日）

- 修复「星系间距查询」在曙光服 / 晨曦服加载失败的问题；三服星系数据已内置进程序，打开即用、无需联网下载
- 星系数据获取逻辑强化：流式读取 + 自动重试，网络波动时更稳定
- 使用说明页小幅更新

### v6.14（2026 年 9 月 24 日）

- 内置模板改放到 `文档\EVE\templates\<模块>\`，不再写在程序目录旁边（程序解压在临时目录、装在 Program Files 都照常可用）
- 升级后自动把程序目录下的旧 `templates` 送进回收站；里面若有你自己加的文件，则原样保留不动

### v6.13（2026 年 9 月 23 日）

- 项目更名为 EVE BOX，界面与目录结构按模块重构
- 其他工具新增：查看聊天记录、配置方案导入、种菜 / 装配 / 总览模板导入、星系间距查询
- 更换程序图标，清理无用设置与代码
- 内置模板打包进主程序，首次运行自动释放到 templates 目录，自动更新不再丢模板
- 修复自动更新后主程序文件名仍是旧名（EVE配置管理工具.exe）的问题

### v6.00（2026 年 8 月 27 日）

- UI 界面大更新，代码重构

历史版本见 [Releases](https://github.com/johngi666/EVEBox/releases)。

## 相关链接

- 项目主页（Gitee）：https://gitee.com/minisangel/EVEBox
- GitHub 镜像：https://github.com/johngi666/EVEBox
- 问题反馈：https://gitee.com/minisangel/EVEBox/issues

## 许可证

MIT License，详见 [LICENSE](LICENSE)。

---

**提醒**：使用前请先备份游戏配置文件。本工具不会删除你的原始文件，但同步 / 覆盖类操作会覆盖目标位置的配置。

<a id="code-signing-policy"></a>
## Code signing policy（代码签名策略）

Free code signing provided by [SignPath.io](https://signpath.io), certificate by [SignPath Foundation](https://signpath.org).

- 团队角色：本项目为单维护者项目。Authors / committers / reviewers / approvers：[@johngi666](https://github.com/johngi666)。
- 签名对象：由本仓库 GitHub Actions 工作流 `.github/workflows/sign-glass.yml` 构建的 `EVE BOX Glass.exe`（Windows x64，单文件 .NET 8）。
- 隐私：本程序不收集、不上传任何个人信息或遥测数据。仅在提供以下已说明功能时访问公共第三方服务：EVE ESI 状态接口（在线人数）、c3q.cc 星系数据（星系间距查询）、GitHub / Gitee 发布信息（更新检查）。这些请求除连接 IP 与通用 User-Agent 外不携带个人信息，也不会向其他网络系统发送数据。
- 每次签名请求均由项目维护者人工审核批准。
