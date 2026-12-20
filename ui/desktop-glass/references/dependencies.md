# 依赖与分发

## 构建端和运行端

| 组件 | 从哪里来 | 何时需要 |
|---|---|---|
| 64 位 Windows PowerShell 5.1、.NET Framework 4.x 编译器、系统 WinMetadata | Windows 11 x64 | 构建 |
| Microsoft.Web.WebView2 SDK 1.0.4402.50 | [固定 NuGet 版本](https://www.nuget.org/packages/Microsoft.Web.WebView2/1.0.4402.50) | 构建时准备，打包两个 DLL |
| WebView2 Evergreen Runtime | [微软运行时](https://developer.microsoft.com/microsoft-edge/webview2/) | 运行。精简系统和受管设备请核对 |
| Noto Sans SC 可变字体 | [Google Fonts 的官方字体目录](https://github.com/google/fonts/tree/main/ofl/notosanssc) | 仅 full 和 subset |
| Python 3、fonttools、brotli | 开发者自己的 Python 环境 | 仅 subset，目标机不用装 |

执行 `scripts/prepare.ps1` 可预热依赖。脚本优先检查 `%LOCALAPPDATA%\DesktopGlassBuild\WebView2\1.0.4402.50` 与当前用户 NuGet 缓存，其次从 NuGet v3 官方地址下载指定版本。显式传入 `-Sdk` 优先使用该路径。未自动安装运行时、编译器或字体。

- 检查整个 nupkg 的 SHA-256，再逐个核对托管库、x64 原生加载器、LICENSE、NOTICE。解压目录也核对四个文件。缓存缺失时 `-Offline` 会退出，避免意外联网。
- `Microsoft.Web.WebView2.Core.dll` 取自 `lib/net462`，通过内存加载。`WebView2Loader.dll` 取自 `runtimes/win-x64/native`，运行时按哈希存放，加载前核对。浏览器内核由系统运行时提供。参考 [WebView2 分发指南](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/distribution)。
- 升级 SDK 时同时更新版本、官方包哈希与四个文件哈希，复核许可后重跑玻璃、实底、关闭和滑块。不要通过跳过校验解决网络或版本问题。
- 临时构建目录与打包资源分开。验收使用临时数据目录及独立的验证用加载器缓存。常规运行的用户数据不会被测试清空。分别指定自己的输出目录，构建同 ID 会更新同名 EXE。发布只带需要的程序和许可，勿上传验收报告里的本机路径或应用内容。

## 字体选择

默认只按顺序声明开源 Noto Sans SC、思源黑体与通用无衬线回退。设备未安装这两个字体时，系统选择的字形可能不同。要求离线一致时带上 `-Font full`。传入的是官方 Noto Sans SC 可变 TTF，不要把任意本机字体套用本包的许可。

~~~powershell
python -m pip install fonttools brotli
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\build.ps1 -InputPath .\assets\example\index.html -AppId org.example.subset -Cards -Font subset -FontFile "D:\fonts\NotoSansSC-VF.ttf"
~~~

`subset.py` 读取 GB2312 常用汉字、ASCII、标点、随包界面和可选 `-ExtraText`。不会上传字符或修改原字体。保留可变轴，将修改版字体家族改名为 Glass Common。动态输入的罕见字仍可能回退。打包完整版本不做子集或重命名。需要其他字体时先核对其实际许可和版权标识，再更改脚本内的许可文件来源。

## 许可边界

- 该技能的原创模板、示例与脚本使用 [MIT](../LICENSE)，再分发时保留版权和许可。使用模板不会替你决定自有页面的许可。
- 字库另受 [SIL OFL 1.1](../licenses/OFL.txt) 约束。完整字体或子集随包分发时保留原版权、许可及保留名称限制。参见 [OFL 保留字体名称说明](https://openfontlicense.org/ofl-reserved-font-names/)。
- WebView2 SDK 的二进制和第三方声明以 [SDK LICENSE](../licenses/WebView2-LICENSE.txt) 与 [SDK NOTICE](../licenses/WebView2-NOTICE.txt) 为准。程序同时内嵌并输出许可。Evergreen Runtime 不打包在 EXE 内。若另行分发运行时需核对对应条款。
- 自有业务、页面依赖、字体文件与衬景图片的权限和致谢由发布者确认。源码包不附带运行时、预编译 DLL、字体或示例大图。

## 故障排查

| 情况 | 处理 |
|---|---|
| 缺 csc、WinMetadata 或编译报 x86 | 使用 Win11 自带的 x64 Windows PowerShell，核对系统组件是否完整 |
| Runtime 版本过旧或初始化失败 | 更新 Evergreen，核对管理员策略、可写的本机应用目录以及是否强制覆盖 WebView 用户数据目录 |
| 页面空白或丢资源 | 检查传入的是干净的静态目录、UTF-8、根目录 index.html、相对 URL 与本地 CSP。单 HTML 模式不搜索相邻资源 |
| 打开只见整块实色 | 查看实际 material、forceSolid 和 engine。再检查全屏容器、Canvas、iframe 背景及用户自定义颜色。不要绕过系统降透 |
| 字体子集缺字 | 把缺字和动态模板加入 UTF-8 字表重建，或改用 full。更换字体后复测行高与换行 |
| 无法覆盖 EXE | 关闭当前同名应用，或换一个输出目录。不要删除用户数据 |
