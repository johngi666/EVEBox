using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Web.Script.Serialization;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;

sealed partial class GlassWindow : Form {
    const int WM_SIZE=5, WM_NCCALCSIZE=0x83, WM_NCHITTEST=0x84, WM_DPICHANGED=0x2E0;
    const uint SPI_GETCLIENTAREAANIMATION=0x1042;
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr CreateWindowEx(int ex,string name,string txt,int style,int x,int y,int w,int h,IntPtr parent,IntPtr menu,IntPtr inst,IntPtr param);
    [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int height,uint flags);
    [DllImport("user32.dll")]static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32.dll")]static extern uint GetDpiForSystem();
    [DllImport("user32.dll")]static extern bool IsZoomed(IntPtr hwnd);
    [DllImport("user32.dll")]static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")]static extern bool ReleaseCapture();
    [DllImport("user32.dll")]static extern IntPtr SendMessage(IntPtr h,int m,IntPtr a,IntPtr b);
    [DllImport("user32.dll",EntryPoint="SystemParametersInfoW")]static extern bool Spi(uint action,uint parameter,out int value,uint flags);
    [StructLayout(LayoutKind.Sequential)]struct RECT{public int L,T,R,B;}
    CoreWebView2Controller controller;
    CoreWebView2 core;
    CoreWebView2Environment env;
    IntPtr layer;
    Backdrop backdrop;
    readonly Site site=new Site();
    EveBoxBridge bridge;
    readonly JavaScriptSerializer json=new JavaScriptSerializer();
    readonly Timer preview=new Timer{Interval=16};
    readonly System.Diagnostics.Stopwatch clock=System.Diagnostics.Stopwatch.StartNew();
    long deadline;
    bool pending;
    readonly Timer settings=new Timer{Interval=2400};
    bool closed,ready,solid,forced,reduced,night,scene,maximized,dragging;
    float dpi=1;
    int amount=8,transmission=80;
    string engine="solid",theme="system";
    int applied,previews;
    bool Opaque {get{return forced||solid||engine=="solid";}}
    protected override CreateParams CreateParams{
        get{var c=base.CreateParams;c.ExStyle|=0x00200000;return c;} // WS_EX_NOREDIRECTIONBITMAP
    }
    protected override void OnPaintBackground(PaintEventArgs e){}
    protected override void OnPaint(PaintEventArgs e){}
    protected override bool ShowWithoutActivation{get{return Boot.Testing;}}
    static bool Preference(string key,bool fallback){
        try{return Convert.ToInt32(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",key,fallback?1:0))!=0;}
        catch{return fallback;}
    }
    void ReadSettings(){
        int value;
        bool r=!Spi(SPI_GETCLIENTAREAANIMATION,0,out value,0)||value==0;
        bool f=SystemInformation.HighContrast||SystemInformation.TerminalServerSession||!Preference("EnableTransparency",true);
        bool dark=theme=="dark" || (theme=="system"&&!Preference("AppsUseLightTheme",true));
        if(reduced==r && forced==f && night==dark)return;
        forced=f;reduced=r;night=dark;
        if(core!=null)Apply();
    }
    static Size MinFor(float scale,Rectangle a){
        return new Size(Math.Min(a.Width,(int)Math.Round(320*scale)),Math.Min(a.Height,(int)Math.Round(300*scale)));
    }
    void ScaleTo(float s,Rectangle r){dpi=s;MinimumSize=MinFor(s,r);}
    public GlassWindow(){
        Text=Boot.Title;AutoScaleMode=AutoScaleMode.None;StartPosition=FormStartPosition.Manual;FormBorderStyle=FormBorderStyle.Sizable;
        var area=Screen.PrimaryScreen.WorkingArea;ScaleTo(GetDpiForSystem()/96f,area);
        int w=Math.Min((int)(1180*dpi),area.Width), h=Math.Min((int)(760*dpi),area.Height);
        Bounds=new Rectangle(area.Left+(area.Width-w)/2,area.Top+(area.Height-h)/2,w,h);
        if(Boot.Testing){ShowInTaskbar=false;Location=new Point(SystemInformation.VirtualScreen.Right+180,90);}
        preview.Tick+=(o,e)=>{
            if(clock.ElapsedMilliseconds>=deadline){
                preview.Stop();pending=false;dragging=false;Draw(false);applied++;Notify();return;
            }
            if(!pending)return;
            pending=false;
            var watch=measuring?System.Diagnostics.Stopwatch.StartNew():null;
            Draw(true);previews++;
            if(watch!=null)previewMs.Add(Round(watch.Elapsed.TotalMilliseconds));
        };
        settings.Tick+=(o,e)=>ReadSettings();
    }
    void Connect(){
        ReadSettings();
        Backdrop.Set(Handle,33,2); // DWM owns the outer corner clip for both child windows
        layer=CreateWindowEx(0x00200020,"Static","",0x50000000,0,0,ClientSize.Width,ClientSize.Height,Handle,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
        try{
            if(layer==IntPtr.Zero)throw new InvalidOperationException("No composition child.");
            backdrop=new Backdrop();backdrop.Attach(Handle,layer);backdrop.Resize(ClientSize.Width,ClientSize.Height);
            engine="composition";
        }catch{Fallback();}
        Apply();
    }
    void Fallback(){
        if(backdrop!=null){try{backdrop.Dispose();}catch{}backdrop=null;}
        Backdrop.Set(Handle,17,0);
        engine=Environment.OSVersion.Version.Build>=22621 && Backdrop.Set(Handle,38,3)==0 ? "acrylic":"solid";
    }
    void Draw(bool fast){
        if(backdrop==null || closed)return;
        try{backdrop.Render(!Opaque&&!scene,amount,dpi,fast);}
        catch{Fallback();Apply();}
    }
    void Apply(){
        if(closed||!IsHandleCreated)return;
        Backdrop.Set(Handle,20,night?1:0);
        Draw(false);
        if(engine=="acrylic" && Backdrop.Set(Handle,38,Opaque||scene?1:3)!=0)engine="solid";
        if(controller!=null)controller.DefaultBackgroundColor=Opaque?(night?Color.FromArgb(16,32,49):Color.FromArgb(240,246,251)):Color.Transparent;
        Notify();
    }
    void Notify(){
        if(!ready||closed)return;
        core.PostWebMessageAsJson(json.Serialize(new {
            v=1,engine=engine,material=Opaque?"solid":"clear-glass",forceSolid=forced||engine=="solid",requestedSolid=solid,
            theme=night?"dark":"light",preference=theme,reduce=reduced,pin=TopMost,max=maximized,blur=amount,
            transmission=transmission,cards=Boot.Cards,scene=scene,sceneUrl=Boot.Scene,title=Boot.Title
        }));
    }
    void LayoutHost(){
        if(closed||!IsHandleCreated||IsIconic(Handle)||ClientSize.Width<1||ClientSize.Height<1)return;
        var r=ClientRectangle;
        if(layer!=IntPtr.Zero)SetWindowPos(layer,(IntPtr)1,0,0,r.Width,r.Height,16);
        if(backdrop!=null)backdrop.Resize(r.Width,r.Height);
        if(controller!=null){controller.Bounds=r;controller.NotifyParentWindowPositionChanged();}
        bool m=IsZoomed(Handle);
        if(maximized!=m){maximized=m;Notify();}
    }
    static int Hit(bool left,bool right,bool top,bool bottom){
        return top?(left?13:right?14:12):bottom?(left?16:right?17:15):left?10:right?11:1;
    }
    void SendBridge(string payload){
        if(closed)return;
        try{
            if(!IsHandleCreated)return;
            BeginInvoke(new Action(()=>{ if(!closed&&core!=null)core.PostWebMessageAsJson(payload); }));
        }catch{}
    }
    void Receive(string message){
        if(closed||String.IsNullOrEmpty(message))return;
        if(message.StartsWith("eb1:",StringComparison.Ordinal)){
            if(bridge==null)bridge=new EveBoxBridge(SendBridge);
            bridge.Handle(message.Substring(4));
            return;
        }
        if(message.Length>48)return;
        var parts=message.Split(':');
        if(parts.Length!=3||parts[0]!="dg1")return;
        string cmd=parts[1],arg=parts[2];int n;
        if(cmd=="ready"){ready=true;Notify();return;}
        if(!ready)return;
        switch(cmd){
        case "min":WindowState=FormWindowState.Minimized;return;
        case "max":WindowState=IsZoomed(Handle)?FormWindowState.Normal:FormWindowState.Maximized;LayoutHost();return;
        case "close":BeginInvoke(new Action(Close));return;
        case "edge":
            if(int.TryParse(arg,out n)&&n>=10&&n<=17&&!IsZoomed(Handle)&&Control.MouseButtons==MouseButtons.Left){
                var p=Cursor.Position;ReleaseCapture();
                SendMessage(Handle,0xA1,(IntPtr)n,(IntPtr)((p.Y<<16)|(p.X&0xffff)));
            }return;
        case "pin":if(arg=="1"||arg=="0"){TopMost=arg=="1";Notify();}return;
        case "theme":
            if(arg!="light"&&arg!="dark"&&arg!="system")return;
            theme=arg;ReadSettings();Notify();return;
        case "solid":if(arg=="1"||arg=="0"){solid=arg=="1";Apply();}return;
        case "scene":if(Boot.Scene!=""&&(arg=="1"||arg=="0")){scene=arg=="1";Apply();}return;
        case "transmission":
            if(int.TryParse(arg,out n)&&n>=0&&n<=100){transmission=n;Notify();}return;
        case "drag":
            dragging=arg=="1";deadline=clock.ElapsedMilliseconds+(dragging?900:40);
            if(!preview.Enabled)preview.Start();
            return;
        case "blur":
            if(!int.TryParse(arg,out n)||n<0||n>48)return;
            amount=n;pending=true;deadline=clock.ElapsedMilliseconds+(dragging?900:85);
            if(!preview.Enabled)preview.Start();
            return;
        }
    }
    protected override void WndProc(ref Message m){
        if(m.Msg==WM_NCCALCSIZE&&m.WParam!=IntPtr.Zero){
            if(IsZoomed(m.HWnd)){
                var a=Screen.FromHandle(m.HWnd).WorkingArea;
                Marshal.StructureToPtr(new RECT{L=a.Left,T=a.Top,R=a.Right,B=a.Bottom},m.LParam,false);
            }
            m.Result=IntPtr.Zero;return;
        }
        base.WndProc(ref m);
        if(closed||!IsHandleCreated)return;
        if(m.Msg==WM_NCHITTEST&&!IsZoomed(m.HWnd)&&m.Result==(IntPtr)1){
            var p=PointToClient(new Point((short)m.LParam.ToInt64(),(short)(m.LParam.ToInt64()>>16)));
            int border=(int)Math.Ceiling(6*dpi);
            m.Result=(IntPtr)Hit(p.X<border,p.X>=ClientSize.Width-border,p.Y<border,p.Y>=ClientSize.Height-border);
        }
        if(m.Msg==WM_DPICHANGED){
            var r=(RECT)Marshal.PtrToStructure(m.LParam,typeof(RECT));
            ScaleTo((m.WParam.ToInt64()&65535)/96f,Screen.FromRectangle(Rectangle.FromLTRB(r.L,r.T,r.R,r.B)).WorkingArea);
            SetWindowPos(Handle,IntPtr.Zero,r.L,r.T,r.R-r.L,r.B-r.T,0x14);Apply();LayoutHost();
        }
        if((m.Msg==0x1A||m.Msg==0x31A||m.Msg==0x320)&&core!=null)ReadSettings();
        if(m.Msg==WM_SIZE){if(controller!=null)controller.IsVisible=!IsIconic(Handle);LayoutHost();}
        if(m.Msg==3&&controller!=null)controller.NotifyParentWindowPositionChanged();
    }
    protected override void OnHandleCreated(EventArgs e){
        base.OnHandleCreated(e);Boot.SetProp(Handle,Boot.Id,(IntPtr)1);
        ScaleTo(GetDpiForWindow(Handle)/96f,Screen.FromHandle(Handle).WorkingArea);
    }
    protected override async void OnShown(EventArgs e){
        base.OnShown(e);
        try{
            Connect();
            CoreWebView2Environment.SetLoaderDllFolderPath(Boot.Loader);
            env=await CoreWebView2Environment.CreateAsync(null,Path.Combine(Boot.Home,"webview"),null);
            if(closed)return;
            var opt=env.CreateCoreWebView2ControllerOptions();
            opt.DefaultBackgroundColor=Color.Transparent;
            if(Boot.Testing)opt.IsInPrivateModeEnabled=true;
            controller=await env.CreateCoreWebView2ControllerAsync(Handle,opt);
            if(closed){controller.Close();return;}
            core=controller.CoreWebView2;
            Apply();LayoutHost();
            var st=core.Settings;
            st.AreDefaultContextMenusEnabled=false;st.IsStatusBarEnabled=false;st.IsBuiltInErrorPageEnabled=false;
            st.IsNonClientRegionSupportEnabled=true;st.AreHostObjectsAllowed=false;st.AreDevToolsEnabled=false;
            st.AreBrowserAcceleratorKeysEnabled=false;st.IsPasswordAutosaveEnabled=false;
            st.IsGeneralAutofillEnabled=false;st.IsZoomControlEnabled=false;
            core.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All);
            core.WebResourceRequested+=(s,a)=>site.Serve(env,a);
            core.NewWindowRequested+=(s,a)=>a.Handled=true;
            core.NavigationStarting+=(s,a)=>{if(a.Uri!=global::Site.Chrome)a.Cancel=true;};
            core.FrameNavigationStarting+=(s,a)=>{if(!a.Uri.StartsWith(global::Site.Origin,StringComparison.Ordinal)&&a.Uri!="about:blank")a.Cancel=true;};
            core.ScreenCaptureStarting+=(s,a)=>a.Cancel=true;
            core.PermissionRequested+=(s,a)=>a.State=CoreWebView2PermissionState.Deny;
            core.DownloadStarting+=(s,a)=>a.Cancel=true;
            core.WebMessageReceived+=(s,a)=>{
                if(a.Source!=global::Site.Chrome)return;
                string m;try{m=a.TryGetWebMessageAsString();}catch{return;}
                if(Boot.Testing)Measure(m);else Receive(m);
            };
            if(Boot.Testing)core.NavigationCompleted+=(s,a)=>Verify();
            controller.IsVisible=true;settings.Start();core.Navigate(global::Site.Chrome);
        }catch(Exception ex){if(!closed){Boot.Fail(ex);Close();}}
    }
    protected override void OnFormClosed(FormClosedEventArgs e){
        closed=true;preview.Dispose();settings.Dispose();
        if(controller!=null)controller.Close();
        if(backdrop!=null)backdrop.Dispose();
        site.Dispose();base.OnFormClosed(e);
    }
}
