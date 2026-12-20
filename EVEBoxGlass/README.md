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

- 配置同步页：真实配置列表（用户/角色、备注、修改时间）、单文件「备份」（复用 BackupCore.BackupSingleFile，带时间戳）
- 备份管理页：备份列表（名称/备注/时间）、备份当前配置、还原（整目录还原前检测客户端，可一键关闭）、删除（回收站）、删除全部、显示位置、备注编辑（行内）
- 三服在线人数（HttpClient）
- 隐私模式开关（仅界面遮蔽；备份备注同样遮蔽）、深浅色切换、打开配置目录
- 其余页面（配置方案、其他工具、使用说明、日志、更新）待迁移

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
| `showBackup` `{name}` | 在资源管理器中显示 |

## 可选调试日志

设置环境变量 `EVEBOX_GLASS_LOG=<文件路径>`，宿主会记录引擎（composition/acrylic/solid）与启动异常。
