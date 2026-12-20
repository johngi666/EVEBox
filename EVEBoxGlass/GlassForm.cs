using System;
using System.Drawing;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Forms;
using EVEBox.Common.Config;
using EVEBox.Features.ConfigSync;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;

namespace EVEBoxGlass
{
    /// <summary>
    /// Desktop Glass 窗口（.NET 8 移植版）：
    /// - WebView2 承载透明页面（内嵌资源站点 + CSP）
    /// - Windows.UI.Composition HostBackdropBrush 作为桌面背景（不截屏）
    /// - 处理 shell 的 dg1: 窗口指令与页面的 eb1: 业务桥
    /// </summary>
    sealed class GlassForm : Form
    {
        const int WM_MOVE = 3, WM_SIZE = 5, WM_NCCALCSIZE = 0x83, WM_NCHITTEST = 0x84, WM_DPICHANGED = 0x2E0;
        const uint SPI_GETCLIENTAREAANIMATION = 0x1042;
        const int WS_EX_NOREDIRECTIONBITMAP = 0x00200000;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr CreateWindowEx(int ex, string name, string txt, int style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int height, uint flags);
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern uint GetDpiForSystem();
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr a, IntPtr b);
        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")] static extern bool Spi(uint action, uint parameter, out int value, uint flags);

        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }

        CoreWebView2Controller controller;
        CoreWebView2 core;
        CoreWebView2Environment env;
        IntPtr layer;
        Backdrop backdrop;
        readonly SiteServer site = new SiteServer();
        readonly EveBoxBridge bridge;

        bool closed, ready, solid, forced, reduced, night, maximized;
        float dpi = 1;
        int amount = 8, transmission = 80, card = 35;
        string engine = "solid", theme = "system";

        bool Opaque => forced || solid || engine == "solid";

        static void Log(string s)
        {
            try
            {
                string p = Environment.GetEnvironmentVariable("EVEBOX_GLASS_LOG");
                if (!string.IsNullOrEmpty(p))
                    File.AppendAllText(p, DateTime.Now.ToString("HH:mm:ss.fff ") + s + Environment.NewLine);
            }
            catch { }
        }

        protected override CreateParams CreateParams
        {
            get { var c = base.CreateParams; c.ExStyle |= WS_EX_NOREDIRECTIONBITMAP; return c; }
        }
        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e) { }

        public GlassForm(ConfigManager configManager, FileListService fileListService, HttpClient http)
        {
            Text = "EVE BOX";
            theme = LoadTheme();
            card = LoadCard();
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.Manual;
            FormBorderStyle = FormBorderStyle.Sizable;
            bridge = new EveBoxBridge(SendBridge, configManager, fileListService, http);

            var area = Screen.PrimaryScreen.WorkingArea;
            ScaleTo(GetDpiForSystem() / 96f, area);
            int w = Math.Min((int)(1180 * dpi), area.Width), h = Math.Min((int)(760 * dpi), area.Height);
            Bounds = new Rectangle(area.Left + (area.Width - w) / 2, area.Top + (area.Height - h) / 2, w, h);
        }

        static string ThemeFile => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EVEBoxGlass", "theme.txt");

        static string LoadTheme()
        {
            try
            {
                if (File.Exists(ThemeFile))
                {
                    string t = File.ReadAllText(ThemeFile).Trim();
                    if (t == "light" || t == "dark" || t == "system") return t;
                }
            }
            catch { }
            return "system";
        }

        static string CardFile => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EVEBoxGlass", "card.txt");

        static int LoadCard()
        {
            try
            {
                if (File.Exists(CardFile) && int.TryParse(File.ReadAllText(CardFile).Trim(), out int v))
                    return Math.Max(0, Math.Min(100, v));
            }
            catch { }
            return 35;
        }

        void SaveCard()
        {
            try
            {
                string dir = Path.GetDirectoryName(CardFile);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(CardFile, card.ToString());
            }
            catch { }
        }

        void SaveTheme()
        {
            try
            {
                string dir = Path.GetDirectoryName(ThemeFile);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(ThemeFile, theme);
            }
            catch { }
        }

        static bool Preference(string key, bool fallback)
        {
            try { return Convert.ToInt32(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", key, fallback ? 1 : 0)) != 0; }
            catch { return fallback; }
        }

        void ReadSettings()
        {
            int value;
            bool r = !Spi(SPI_GETCLIENTAREAANIMATION, 0, out value, 0) || value == 0;
            bool f = SystemInformation.HighContrast || SystemInformation.TerminalServerSession || !Preference("EnableTransparency", true);
            bool dark = theme == "dark" || (theme == "system" && !Preference("AppsUseLightTheme", true));
            if (reduced == r && forced == f && night == dark) return;
            forced = f; reduced = r; night = dark;
            if (core != null) Apply();
        }

        void ScaleTo(float s, Rectangle area)
        {
            dpi = s;
            MinimumSize = new Size(Math.Min(area.Width, (int)Math.Round(760 * s)), Math.Min(area.Height, (int)Math.Round(520 * s)));
        }

        void Connect()
        {
            ReadSettings();
            Backdrop.Set(Handle, 33, 2); // 圆角
            layer = CreateWindowEx(0x00200020, "Static", "", 0x50000000, 0, 0, ClientSize.Width, ClientSize.Height, Handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            try
            {
                if (layer == IntPtr.Zero) throw new InvalidOperationException("No composition child.");
                backdrop = new Backdrop();
                backdrop.Attach(Handle, layer);
                backdrop.Resize(ClientSize.Width, ClientSize.Height);
                engine = "composition";
            }
            catch (Exception ex) { Log("composition failed: " + ex.Message); Fallback(); }
            Log("engine=" + engine + " active=" + (backdrop != null && backdrop.Active));
            Apply();
        }

        void Fallback()
        {
            if (backdrop != null) { try { backdrop.Dispose(); } catch { } backdrop = null; }
            Backdrop.Set(Handle, 17, 0);
            engine = Environment.OSVersion.Version.Build >= 22621 && Backdrop.Set(Handle, 38, 3) == 0 ? "acrylic" : "solid";
        }

        void Draw()
        {
            if (backdrop == null || closed) return;
            try { backdrop.Render(!Opaque, amount); }
            catch { Fallback(); Apply(); }
        }

        void Apply()
        {
            if (closed || !IsHandleCreated) return;
            Backdrop.Set(Handle, 20, night ? 1 : 0);
            Draw();
            if (engine == "acrylic" && Backdrop.Set(Handle, 38, Opaque ? 1 : 3) != 0) engine = "solid";
            if (controller != null)
                controller.DefaultBackgroundColor = Opaque
                    ? (night ? Color.FromArgb(16, 32, 49) : Color.FromArgb(240, 246, 251))
                    : Color.Transparent;
            Notify();
        }

        void Notify()
        {
            if (!ready || closed || core == null) return;
            string json = JsonSerializer.Serialize(new
            {
                v = 1,
                engine = engine,
                material = Opaque ? "solid" : "clear-glass",
                forceSolid = forced || engine == "solid",
                requestedSolid = solid,
                theme = night ? "dark" : "light",
                preference = theme,
                reduce = reduced,
                pin = TopMost,
                max = maximized,
                blur = amount,
                transmission = transmission,
                card = card,
                cards = true,
                scene = false,
                sceneUrl = "",
                title = Text
            });
            try { core.PostWebMessageAsJson(json); } catch { }
        }

        void LayoutHost()
        {
            if (closed || !IsHandleCreated || IsIconic(Handle) || ClientSize.Width < 1 || ClientSize.Height < 1) return;
            var r = ClientRectangle;
            if (layer != IntPtr.Zero) SetWindowPos(layer, (IntPtr)1, 0, 0, r.Width, r.Height, 16);
            if (backdrop != null) backdrop.Resize(r.Width, r.Height);
            if (controller != null) { controller.Bounds = r; controller.NotifyParentWindowPositionChanged(); }
            bool m = IsZoomed(Handle);
            if (maximized != m) { maximized = m; Notify(); }
        }

        static int Hit(bool left, bool right, bool top, bool bottom)
        {
            return top ? (left ? 13 : right ? 14 : 12) : bottom ? (left ? 16 : right ? 17 : 15) : left ? 10 : right ? 11 : 1;
        }

        void SendBridge(string payload)
        {
            if (closed) return;
            try
            {
                if (!IsHandleCreated) return;
                BeginInvoke(new Action(() =>
                {
                    if (!closed && core != null)
                    {
                        try { core.PostWebMessageAsJson(payload); } catch { }
                    }
                }));
            }
            catch { }
        }

        void Receive(string message)
        {
            if (closed || string.IsNullOrEmpty(message)) return;
            if (message.StartsWith("eb1:", StringComparison.Ordinal))
            {
                bridge.Handle(message.Substring(4));
                return;
            }
            if (message.Length > 48) return;
            var parts = message.Split(':');
            if (parts.Length != 3 || parts[0] != "dg1") return;
            string cmd = parts[1], arg = parts[2];
            int n;
            if (cmd == "ready") { ready = true; Notify(); return; }
            if (!ready) return;
            switch (cmd)
            {
                case "min": WindowState = FormWindowState.Minimized; return;
                case "max": WindowState = IsZoomed(Handle) ? FormWindowState.Normal : FormWindowState.Maximized; LayoutHost(); return;
                case "close": BeginInvoke(new Action(Close)); return;
                case "edge":
                    if (int.TryParse(arg, out n) && n >= 10 && n <= 17 && !IsZoomed(Handle) && Control.MouseButtons == MouseButtons.Left)
                    {
                        var p = Cursor.Position;
                        ReleaseCapture();
                        SendMessage(Handle, 0xA1, (IntPtr)n, (IntPtr)((p.Y << 16) | (p.X & 0xffff)));
                    }
                    return;
                case "pin": if (arg == "1" || arg == "0") { TopMost = arg == "1"; Notify(); } return;
                case "theme":
                    if (arg != "light" && arg != "dark" && arg != "system") return;
                    theme = arg; SaveTheme(); ReadSettings(); Notify(); return;
                case "solid": if (arg == "1" || arg == "0") { solid = arg == "1"; Apply(); } return;
                case "scene": return;
                case "transmission": if (int.TryParse(arg, out n) && n >= 0 && n <= 100) { transmission = n; Notify(); } return;
                case "card": if (int.TryParse(arg, out n) && n >= 0 && n <= 100) { card = n; SaveCard(); Notify(); } return;
                case "drag": return;
                case "blur":
                    if (!int.TryParse(arg, out n) || n < 0 || n > 48) return;
                    amount = n; Draw(); Notify(); return;
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_NCCALCSIZE && m.WParam != IntPtr.Zero)
            {
                if (IsZoomed(m.HWnd))
                {
                    var a = Screen.FromHandle(m.HWnd).WorkingArea;
                    Marshal.StructureToPtr(new RECT { L = a.Left, T = a.Top, R = a.Right, B = a.Bottom }, m.LParam, false);
                }
                m.Result = IntPtr.Zero; return;
            }
            base.WndProc(ref m);
            if (closed || !IsHandleCreated) return;
            if (m.Msg == WM_NCHITTEST && !IsZoomed(m.HWnd) && m.Result == (IntPtr)1)
            {
                var p = PointToClient(new Point((short)m.LParam.ToInt64(), (short)(m.LParam.ToInt64() >> 16)));
                int border = (int)Math.Ceiling(6 * dpi);
                m.Result = (IntPtr)Hit(p.X < border, p.X >= ClientSize.Width - border, p.Y < border, p.Y >= ClientSize.Height - border);
            }
            if (m.Msg == WM_DPICHANGED)
            {
                var r = (RECT)Marshal.PtrToStructure(m.LParam, typeof(RECT));
                ScaleTo((m.WParam.ToInt64() & 65535) / 96f, Screen.FromRectangle(Rectangle.FromLTRB(r.L, r.T, r.R, r.B)).WorkingArea);
                SetWindowPos(Handle, IntPtr.Zero, r.L, r.T, r.R - r.L, r.B - r.T, 0x14);
                Apply(); LayoutHost();
            }
            if ((m.Msg == 0x1A || m.Msg == 0x31A || m.Msg == 0x320) && core != null) ReadSettings();
            if (m.Msg == WM_SIZE) { if (controller != null) controller.IsVisible = !IsIconic(Handle); LayoutHost(); }
            if (m.Msg == WM_MOVE && controller != null) controller.NotifyParentWindowPositionChanged();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ScaleTo(GetDpiForWindow(Handle) / 96f, Screen.FromHandle(Handle).WorkingArea);
        }

        protected override async void OnShown(EventArgs e)
        {
            base.OnShown(e);
            try
            {
                Connect();
                string userDataFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EVEBoxGlass", "webview");
                Directory.CreateDirectory(userDataFolder);
                env = await CoreWebView2Environment.CreateAsync(null, userDataFolder, null);
                if (closed) return;
                controller = await env.CreateCoreWebView2ControllerAsync(Handle);
                if (closed) { controller.Close(); return; }
                controller.DefaultBackgroundColor = Color.Transparent;
                core = controller.CoreWebView2;
                Apply(); LayoutHost();

                var st = core.Settings;
                st.AreDefaultContextMenusEnabled = false;
                st.IsStatusBarEnabled = false;
                st.IsBuiltInErrorPageEnabled = false;
                st.IsNonClientRegionSupportEnabled = true;
                st.AreHostObjectsAllowed = false;
                st.AreDevToolsEnabled = false;
                st.AreBrowserAcceleratorKeysEnabled = false;
                st.IsPasswordAutosaveEnabled = false;
                st.IsGeneralAutofillEnabled = false;
                st.IsZoomControlEnabled = false;

                core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
                core.WebResourceRequested += (s, a) => site.Serve(env, a);
                core.NewWindowRequested += (s, a) => a.Handled = true;
                core.NavigationStarting += (s, a) => { if (a.Uri != SiteServer.Chrome) a.Cancel = true; };
                core.FrameNavigationStarting += (s, a) =>
                {
                    if (!a.Uri.StartsWith(SiteServer.Origin, StringComparison.Ordinal) && a.Uri != "about:blank") a.Cancel = true;
                };
                core.ScreenCaptureStarting += (s, a) => a.Cancel = true;
                core.PermissionRequested += (s, a) => a.State = CoreWebView2PermissionState.Deny;
                core.DownloadStarting += (s, a) => a.Cancel = true;
                core.WebMessageReceived += (s, a) =>
                {
                    if (a.Source != SiteServer.Chrome) return;
                    string msg;
                    try { msg = a.TryGetWebMessageAsString(); } catch { return; }
                    Receive(msg);
                };

                controller.IsVisible = true;
                core.Navigate(SiteServer.Chrome);
            }
            catch (Exception ex)
            {
                Log("startup failed: " + ex);
                if (!closed)
                {
                    MessageBox.Show("启动失败：" + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    Close();
                }
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            closed = true;
            if (controller != null) { try { controller.Close(); } catch { } controller = null; }
            if (backdrop != null) { try { backdrop.Dispose(); } catch { } backdrop = null; }
            site.Dispose();
            base.OnFormClosed(e);
        }
    }
}
