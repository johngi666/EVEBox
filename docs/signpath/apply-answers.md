# SignPath Foundation 申请文案（English · 直接复制到申请表）

> 申请入口：https://signpath.org/apply （用 GitHub 账号 `johngi666` 登录；GitHub 与 SignPath 都要开 2FA）
> 申请前确认：GitHub 仓库默认分支 README 已包含 "Code signing policy" 段（本仓库已加）。

## Project

- **Project name**: EVE BOX
- **Repository**: https://github.com/johngi666/EVEBox
- **License**: MIT (OSI-approved, see LICENSE)
- **Project homepage / download page**: https://github.com/johngi666/EVEBox ; https://gitee.com/minisangel/EVEBox
- **Release page**: https://github.com/johngi666/EVEBox/releases
- **Primary language / stack**: C#, .NET 8, WinForms + WebView2 (EVEBoxGlass)
- **Maintainer**: https://github.com/johngi666 (single-maintainer project; authors, reviewers and approvers are all @johngi666)

## Description

EVE BOX is a free, open-source Windows utility for EVE Online players that manages the game's
local configuration files: it backs up and restores configuration files, synchronizes settings
between accounts/characters, imports fitting / planetary-interaction / overview templates, lets
users search and export their locally stored chat logs, and calculates system distances.
It does not interact with the game client at runtime, does not read game memory, and is not a
hacking/cheating tool; it only edits local configuration files in the user's Documents folder and
reads public game data.

## What should be signed

- Artifact: `EVE BOX.exe` (the new glass-style UI; the project assembly is `EVEBoxGlass/EVEBoxGlass.csproj`,
  but the released file keeps the historical program name `EVE BOX.exe`; Windows x64, single-file .NET 8 build)
- Build: GitHub Actions workflow `.github/workflows/sign-glass.yml` on windows-latest:
  `dotnet publish EVEBoxGlass/EVEBoxGlass.csproj -c Release -r win-x64` (then the exe is named `EVE BOX.exe`)
- The build is deterministic from the public repository (SDK version pinned in global.json).

## Why we need signing

The executable is currently unsigned. Windows SmartScreen warns "unknown publisher", and Chinese
antivirus products (Tencent PC Manager, 360, Huorong) frequently flag the self-contained single-file
executable as a false positive. Code signing will remove the "unknown publisher" warning and greatly
reduce false positives for our users.

## Release history

The project has been publicly released since v5.x (GitHub and Gitee); the latest public release is
v6.19, and the repository now contains the v6.20 code with the new glass UI (which will become the
main branch). Existing releases have a few hundred downloads in total.

## Privacy

EVE BOX does not collect or transmit personal data or telemetry. Network requests are only made to
public services to provide documented features:
- EVE ESI status endpoints (server player counts)
- c3q.cc public galaxy data (system distance tool)
- GitHub / Gitee release metadata (update checks)
These requests contain no personal information beyond the connection's IP address and a generic
User-Agent string. No data is sent to other networked systems unless requested by the user or
required by these documented features.

## Code signing policy

See the "Code signing policy" section of the repository README:
https://github.com/johngi666/EVEBox#code-signing-policy

## Contact

GitHub: @johngi666 (maintainer)
