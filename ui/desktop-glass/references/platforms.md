# 已有桌面工程的接入参考

这里仅提供迁移指引。随包的 C# 模板、构建与自检脚本只负责 Windows 11 x64。这三种接入方法没有随包编译或实机验证。

先把 [glass.css](../assets/web/glass.css) 引入现有项目。原生层报告成功前把 `data-dg-material` 设为 `solid`，成功后再用 `clear-glass`。显式设置根元素 `data-dg-theme="light"` 或 `dark`、`data-dg-page="cards"` 或 `paper`。背景清空到 WebView 根节点，文字放入 `.dg-card`，浮层用 `.dg-dialog`。在系统减少透明度或效果不可用时，将宿主与网页一同切回实底。

## Tauri 2

已是 Tauri 项目时沿用现有壳。在对应的 Windows 平台窗口配置中开启透明，按需要选择系统效果。以下为单窗口片段，合并进项目已有配置。

~~~json
{
  "app": {
    "windows": [{
      "label": "main",
      "transparent": true,
      "decorations": false,
      "noRedirectionBitmap": true,
      "windowEffects": { "effects": ["acrylic"] }
    }]
  }
}
~~~

保留原有 label，核对当前版本的 [窗口配置](https://v2.tauri.app/reference/config/) 和 [效果 API](https://v2.tauri.app/reference/javascript/api/namespacewindow/)。Windows 的 noRedirectionBitmap 可帮助避免白闪，Acrylic 的效果和拖动性能依赖系统。用 `data-tauri-drag-region` 标出真正可拖区域，按钮独立命中，只给本地窗口必要的 capabilities。macOS 使用其可用的材质。不同版本的透明度选项有变更，先看 [Tauri 2.12.1 发布说明](https://v2.tauri.app/release/tauri/v2.12.1/)，不要照搬旧版私有 API 配置。

## Electron

保留原有主进程和 preload。先验证纯透明窗口，再单独验证当前系统支持的材质路径。不要假定每个透明窗口都支持任意组合的系统效果。

~~~js
const win = new BrowserWindow({
  width: 860, height: 620, frame: false, transparent: true,
  backgroundColor: '#00000000', show: false,
  webPreferences: { contextIsolation: true, nodeIntegration: false, sandbox: true }
})
win.once('ready-to-show', () => win.show())
win.loadFile('dist/index.html')
~~~

在 Windows 11 22H2 及以上可按版本试用 `win.setBackgroundMaterial('acrylic')`。macOS 可评估 `vibrancy`。通过受限 preload 暴露外观和窗口动作，验证消息来源，不开放任意 IPC。顶栏设置 `app-region: drag`，按钮设置 `no-drag`。透明窗的缩放、最大化与阴影存在平台限制，按 [透明窗口限制](https://www.electronjs.org/docs/latest/tutorial/custom-window-styles) 和 [系统材质 API](https://www.electronjs.org/docs/latest/api/base-window) 分别测试，失败用普通窗口和实底。

## macOS 原生

将 NSWindow 设为非不透明并使用透明背景，在内容区把 NSVisualEffectView 放在 WKWebView 的背后，两层贴满同一窗口。以下片段假设已完成 Auto Layout。

~~~swift
window.isOpaque = false
window.backgroundColor = .clear
effectView.blendingMode = .behindWindow
effectView.material = .underWindowBackground
effectView.state = .followsWindowActiveState
if #available(macOS 12.0, *) {
    webView.underPageBackgroundColor = .clear
}
~~~

[behindWindow](https://developer.apple.com/documentation/appkit/nsvisualeffectview/blendingmode-swift.enum/behindwindow) 让系统处理窗口后方材质。[underPageBackgroundColor](https://developer.apple.com/documentation/webkit/wkwebview/underpagebackgroundcolor) 控制页面下方底色，单独设置它无法保证整个网页绘制层透明。结合目标系统的公开 WebKit API 与 HTML 根背景做实机验证，避免依赖未公开的 KVC 开关。监听 NSWorkspace 的减少透明度和减弱动态偏好。无法获得预期的材质时保留实底。不要为了模拟透明而申请屏幕录制权限。
