# EVE BOX · Desktop Glass UI（PoC）

> 基于 [Desktop Glass](https://github.com/GitUser-Ov/desktop-glass)（MIT，作者 JamesMaker）的
> Windows 11 原生透明 WebView2 壳，重做 EVE BOX 的界面。
> 本目录是 `ui/desktop-glass` 分支上的 PoC，**老版本 WinForms 仍保留在 `main` 分支和 E:\\EVE\\EVEtools\\EVE BOX.exe**。

## 当前 PoC 范围

- 只迁移了 **配置同步** 页（只读）：
  - 读取 `evesync_config.json`：服务器、配置目录、备份目录、隐私模式、角色名缓存、用户备注
  - 扫描配置目录，列出用户配置文件 / 角色配置文件（含修改时间）
  - 三服在线人数（C# 原生 HTTP，不受页面 CSP 限制）
  - 隐私模式开关（界面级遮蔽，不写回配置）
  - 深色 / 浅色切换（Desktop Glass 原生主题）
  - 打开当前配置文件夹
- 其它导航入口（备份管理、配置方案、其他工具等）只提示“待迁移”
- 写操作（备份 / 同步 / 快捷覆盖）**尚未接入**，仅为防误操作保留了按钮占位

## 架构

```
EVE BOX 页面 (app/)  ← postMessage →  shell.js  ← chrome.webview →  宿主 Window.cs
      ↑                                    ↑                              ↓
      └────────── PostWebMessageAsJson ────┴──────────── EveBoxBridge.cs（只读业务桥）
```

- `assets/windows/`：Desktop Glass 壳源码 + `EveBoxBridge.cs`（新增业务桥）+ `Window.cs`（改了两处：`eb1:` 消息分发、默认窗口 1180×760）
- `assets/web/`：Desktop Glass 网页壳（`shell.js` 增加了 iframe ↔ 宿主的消息中转）
- `app/`：EVE BOX 新界面（HTML/CSS/JS，无构建依赖）
- `scripts/`：Desktop Glass 原始构建 / 验收脚本（未改）

## 业务桥协议

页面 iframe 发：

```js
parent.postMessage({ eb: 1, id: 1, cmd: 'scan', data: {} }, '*');
```

宿主返回（由 shell.js 转发回 iframe）：

```js
{ eb: 1, id: 1, ok: true, result: { ... } }
```

当前命令：`state`、`scan`、`status`、`openFolder`。

## 配置查找顺序

1. 环境变量 `EVEBOX_CONFIG_DIR`
2. 程序 exe 所在目录（与 exe 同目录放 `evesync_config.json` 即可）
3. 当前工作目录

## 构建

```powershell
# 在仓库根目录 E:\\EVEBox
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\ui\desktop-glass\scripts\build.ps1 `
  -InputPath .\ui\desktop-glass\app -AppId org.evebox.glass -Title "EVE BOX" -Cards -Motion `
  -OutDir "E:\EVEBox\poc-output"
```

首次构建会从 NuGet 下载 WebView2 SDK（1.0.4402.50），之后可以用 `-Offline`。

## 验收

```powershell
$env:EVEBOX_CONFIG_DIR = 'E:\EVE\EVEtools'
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\ui\desktop-glass\scripts\verify.ps1 `
  -Exe "E:\EVEBox\poc-output\org.evebox.glass.exe"
```

## 已知限制（迁移完整 UI 前要解决）

- 写操作（备份 / 同步 / 还原 / 清理 / 更新 / 关闭客户端）都需要新增桥命令
- 原 WinForms 的全部业务逻辑在 .NET 8；壳是 .NET Framework 4.x 编译，无法直接引用，
  需要把业务逻辑抽成独立库、通过桥暴露，或者把壳改成 .NET 8 宿主
- 文件夹选择、消息提示、托盘、自动更新等原生交互需要另做桥接


---

> **方案 A 已落地（2026-12-20）**：当前推荐使用 `EVEBoxGlass/`（.NET 8 宿主，项目引用复用旧业务层，见 `EVEBoxGlass/README.md`）。
> 本目录（`ui/desktop-glass`）保留为 Desktop Glass 网页壳/页面与 .NET Framework PoC 参考。
