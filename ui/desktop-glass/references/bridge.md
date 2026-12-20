# 页面与宿主

## 在页面里接入

默认标题栏已包括拖拽、双击、外观、置顶、最小化、最大化和关闭。无需自己接线。包内入口会自动先加载 [glass.css](../assets/web/glass.css) 和 [page.js](../assets/web/page.js)。如需在业务页面控制窗口，先检查桥是否存在。

~~~js
const host = window.DesktopGlass
function reflect(s) {
  if (!s) return
  // 依据宿主确认后的实际值渲染。不要在回调里无条件回写设置。
  document.querySelector('[data-status]')?.replaceChildren(s.material)
}
reflect(host?.state)
addEventListener('desktopglasschange', e => reflect(e.detail))
host?.set('theme', 'dark')
host?.set('transmission', 85)
host?.set('blur', 8)
~~~

| 调用 | 范围及返回状态 |
|---|---|
| `set('theme', value)` | `'system'`、`'light'`、`'dark'`，偏好为 `preference`，实际为 `theme` |
| `set('solid', boolean)` | 实底偏好 `requestedSolid`。只读 `forceSolid` 表示环境限制，`material` 为 `'solid'` 或 `'clear-glass'` |
| `set('transmission', 0…100)` | 0 盖满底色，100 移除公共遮罩。阅读卡仍有独立底色 |
| `set('blur', 0…48)` | 取整数，单位为逻辑 px。0 关闭额外模糊。Acrylic 由系统控制，不保证半径 |
| `set('scene', boolean)` | 仅当 `sceneUrl` 非空时有效，切换到随包发布的衬景，默认关 |
| `set('pin', boolean)` | 窗口置顶，以 `pin` 回执为准 |
| `settings()`、`window('min' / 'max' / 'close')` | 打开外观、最小化、最大化或还原、关闭。关闭前先保存业务数据 |

`state` 是当前只读快照。还包括版本 `v: 1`、引擎 `engine`、减弱动效 `reduce`、最大化 `max`、标题 `title` 与分卡模式 `cards`。设置仅在本次运行有效。若需保存偏好，由页面自行保存用户选择，勿把系统强制实底写回用户偏好。

页面根元素有 `data-dg-theme`、`data-dg-material`、`data-dg-reduce`、`data-dg-page="cards|paper"`，可直接作为样式选择器。普通网页预览没有原生桥，保留默认颜色和业务交互。

## 传输和安全边界

- 只有壳页 `https://desktop-glass.invalid/_dg/shell.html` 的消息由宿主处理。子页面与壳同源，属于同一信任域。应用必须是可信代码。不要用此壳打开不受信任的 HTML。
- 宿主读取形式为 `dg1:动作:参数` 的字符串。开关只认 0 和 1。壳发送 `ready` 后，宿主通过 JSON 回执同步状态。其余内部指令为 `drag` 和 `edge`，后者仅接受按下主键时的 10–17。没有任意命令、文件读取或执行脚本的消息。新增消息要验证来源、参数类型、长度、范围和授权。
- 资源来自嵌入的 ZIP，按路径映射、忽略查询字符串，不开本机端口。强制本地 CSP 与权限策略，拒绝非本地导航、新窗口、屏幕共享请求、摄像头、麦克风和下载。WebView2 Runtime 自身更新和系统行为由系统管理。不要据此声称任意网页已被安全隔离。
- 每个 AppId 有单独的 WebView 数据文件夹和会话互斥量。更换 ID 会产生全新数据目录。发布升级时沿用 ID，避免复用其他产品的 ID。不要混用强制指定全局 WebView2 用户目录的环境变量或企业策略。

## 合成路径

1. `Boot.cs` 先设置透明的 WebView2 初始背景，窗口无重定向位图。控制器创建参数和导航前背景也设为透明，避免首帧白闪。窗口负责 DWM 圆角，原生子层和网页共同受裁切。
2. `Backdrop.cs` 使用 Windows.UI.Composition 的 HostBackdropBrush。高斯效果对象在启动时创建一次，拖动仅按计时器合并调整透明度，松手写最终的模糊量。网页端按动画帧合并输入。切换衬景时关闭桌面画刷，显示自有图片的两层 CSS 合成。两条路径都不读取桌面位图。
3. 若创建画刷失败，在支持的系统尝试 DWM 的 transient 材质，再退到实底。系统关闭透明度、远程会话或高对比度时直接实底。读 `SPI_GETCLIENTAREAANIMATION` 并同步动态偏好。通过窗口系统通知和低频复查处理切换。
4. 顶栏空白是原生非客户区，按钮使用 no-drag。八个边缘区域沿用 Windows 命中码。DPI 变化时使用推荐窗口矩形和工作区重算 320 × 300 逻辑像素的最小尺寸。最大化时停用边缘缩放。

## 可选动效

带 `-Motion` 时，在 DOM 就绪后可用 [motion.js](../assets/web/motion.js)。

~~~js
// 每行的 data-flip 等于其稳定业务 ID
GlassMotion.flip(list, () => {
  saveOrder()
  paintRows()
})
GlassMotion.hint(point, showHint, hideHint)
~~~

`flip` 面向同步提交 DOM 的列表。使用异步框架时，在框架的提交前后钩子读取位置，避免在未完成 DOM 更新时测量。触摸抬手保留提示约 2.1 秒。读取 `GlassMotion.reduce()` 后再决定是否播放自有动效。

相关依据见微软的 [WebView2 通信安全](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/security)、[控制器默认底色](https://learn.microsoft.com/en-us/dotnet/api/microsoft.web.webview2.core.corewebview2controlleroptions.defaultbackgroundcolor)、[DWM 窗口属性](https://learn.microsoft.com/windows/win32/api/dwmapi/ne-dwmapi-dwmwindowattribute) 和 [系统偏好 API](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-systemparametersinfow)。
