# EVE BOX Glass（.NET 8 宿主）

方案 A：把 Desktop Glass 窗口迁到 .NET 8，直接复用现有 EVE BOX 业务层（ConfigManager / FileListService / ServerInfo 等）。
网页壳与页面仍来自 `ui/desktop-glass`（MIT，作者 JamesMaker）。

## 结构

```
EVEBoxGlass/
├─ Program.cs        入口：单实例、配置目录解析（EVEBOX_CONFIG_DIR → exe 目录 → 当前目录）、创建业务对象
├─ GlassForm.cs      窗口：WebView2 + Windows.UI.Composition HostBackdropBrush + dg1/eb1 消息处理
├─ Backdrop.cs       .NET 8 移植版合成层（HostBackdropBrush；未移植可调半径高斯模糊）
├─ SiteServer.cs     内嵌资源站点 + CSP；对 index.html 自动注入 glass.css / page.js
├─ EveBoxBridge.cs   业务桥（state / scan / status / openFolder）：直接调用旧业务代码
└─ 嵌入资源          ui/desktop-glass/app/{index.html,app.css,app.js} + assets/web/*（shell 等）
```

## 与任务栏老版本的关系

- 引用 `..\EVEBox.csproj`（项目引用），业务逻辑只有一份
- 旧 WinForms 程序 `EVE BOX.exe` 不动；新程序叫 `EVE BOX Glass.exe`
- 两者共用同目录的 `evesync_config.json`

## 构建

```powershell
# 在仓库根目录 E:\\EVEBox
dotnet build EVEBoxGlass/EVEBoxGlass.csproj

# 单文件发布
dotnet publish EVEBoxGlass/EVEBoxGlass.csproj -c Release -r win-x64 -o <输出目录>
```

依赖：.NET 8 SDK、Windows 11 x64、WebView2 Runtime；NuGet 包 `Microsoft.Web.WebView2 1.0.2903.40`。

## 当前能力

- 配置同步页：真实配置列表（用户/角色、备注、修改时间）、单文件「备份」（复用 BackupCore.BackupSingleFile，带时间戳）、
  单文件「同步」弹窗（多选目标，复用 SyncService.CopyFileToTargets）、快捷覆盖（SyncCore.Inventory 校验 + FileSyncManager.FullSync）、
  切换服务器（快速查找/手动选 settings_Default）、选择配置文件夹、点击用户单元格编辑用户备注
- 备份管理页：备份列表（名称/备注/时间）、备份当前配置、还原（整目录还原前检测客户端，可一键关闭）、删除（回收站）、删除全部、显示位置、备注编辑（行内）
- 配置方案管理页：方案列表（名称/文件夹/最近使用）、切换、更新、备份、还原、移除、添加、新建、打开
- 其他工具：
  - 配置方案导入（ConfigSchemeImportService）：内置方案包列表、导入（覆盖同类型文件）、自定义包、打开目标
  - 种菜/装配/总览模板导入（TemplateImportService）：内置模板、自定义导入、打开目标
  - 星系间距查询（C3qSystemDataSource + SystemSearch + SystemDistanceCalculator）：搜索候选、计算光年距离
  - 查看聊天记录（ChatLogService + ChatLogCleanupCore）：扫描角色/频道索引、按时间段提取合并 txt 并打开记事本、清理旧记录（按保留天数，送回收站）
  - 舰载扫描入口已按用户要求移除
- 使用说明（HelpText）、操作日志（LogService，新宿主内存日志）、更新（版本信息 + 线上检查 + 打开发布页）
- 三服在线人数（HttpClient）
- 隐私模式开关（界面遮蔽 + 写入配置）、深浅色切换（偏好持久化到 %LOCALAPPDATA%\EVEBoxGlass\theme.txt）、舰船标签开关、打开配置目录
- 全局毛玻璃：外观面板新增「卡片不透明度」滑块（0~100%，默认 35%）→ 宿主状态 `card` → shell.js/page.js 写 inline `--dg-alpha`，
  卡片/侧栏/标题栏/工具栏统一跟随；偏好持久化到 %LOCALAPPDATA%\EVEBoxGlass\card.txt；「透光」仍控制背景层；
  滚动条、输入框同步半透明；弹窗保持高不透明度
- 启动时释放内置模板到 文档\EVE\templates（与旧版一致）

## 业务桥命令（eb1）

| 命令 | 说明 |
|---|---|
| `state` / `scan` / `status` / `openFolder` | 基础状态、配置目录扫描、在线人数、打开目录 |
| `backupSingleFile` `{fileName}` | 单文件备份 → 带时间戳的新文件 |
| `backupList` | 备份列表（含 kind/user/char/folder、备注、时间） |
| `backupNow` | 整目录备份 |
| `restoreBackup` `{name, force?}` | 还原；整目录备份遇客户端运行时返回 `needCloseClient`，force 后先关客户端 |
| `deleteBackup` `{name}` / `deleteAllBackups` | 删除（回收站）并清理备注 |
| `saveBackupRemark` `{name, remark}` | 保存备份备注（空=删除） |
| `saveUserRemark` `{id, remark}` | 保存用户备注（空=删除） |
| `switchServer` `{server, path?}` | 切换服务器并查找/校验配置文件夹 |
| `setConfigFolder` `{path, server?}` | 手动设置配置文件夹 |
| `syncSingle` `{fileName, targetFiles, force?}` | 单文件同步到选中的目标文件 |
| `syncAll` `{force?}` | 快捷覆盖（完整覆盖） |
| `showBackup` `{name}` | 在资源管理器中显示 |
| `help` / `logs` / `clearLogs` / `appInfo` / `checkUpdate` | 使用说明、操作日志、版本信息与更新检查 |
| `openUrl` `{url}` | 用默认浏览器打开 http/https 链接 |
| `pickFolder` / `pickFile` | 宿主端选择文件夹/文件（选完返回路径） |
| `schemeList` / `schemeSwitch` / `schemeUpdate` / `schemeBackup` / `schemeRestore` / `schemeRemove` / `schemeShow` / `schemeCreate` / `schemeAdd` | 配置方案管理 |
| `templateList` / `templateImport` / `templateOpenTarget` | 4 类导入（配置方案/种菜/装配/总览） |
| `distanceSearch` / `distanceCalc` | 星系搜索与间距计算 |
| `chatLogScan` / `chatLogExtract` / `chatLogCleanup` / `chatLogOpenDir` | 聊天记录索引、提取、清理（回收站）、打开目录 |
| `shipTagState` / `shipTagToggle` / `savePrivacy` | 舰船标签开关、隐私模式写入 |

## 可选调试日志

设置环境变量 `EVEBOX_GLASS_LOG=<文件路径>`，宿主会记录引擎（composition/acrylic/solid）与启动异常。
