using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;

internal static class Boot {
    static readonly Assembly Bundle = Assembly.GetExecutingAssembly();
    internal static string Id, Title, Home, Loader, Scene, FontMode, Report;
    internal static bool Cards, Testing;
    internal static int ExitCode;
    internal static byte[] Read(string key) {
        using (var stream = Bundle.GetManifestResourceStream(key))
        using (var ms = new MemoryStream()) {
            if (stream == null) throw new InvalidDataException(key);
            stream.CopyTo(ms);
            return ms.ToArray();
        }
    }
    internal static string Text(string name) { return Encoding.UTF8.GetString(Read(name)); }
    static string Digest(byte[] data) {
        using (var hash = SHA256.Create()) return BitConverter.ToString(hash.ComputeHash(data)).Replace("-","");
    }
    // Materialize only a versioned native loader and the bundled notices. Recheck the DLL on every run.
    static void Install(string path, byte[] bytes) {
        if (File.Exists(path) && Digest(File.ReadAllBytes(path)) == Digest(bytes)) return;
        var temp = path + "." + Guid.NewGuid().ToString("N");
        try {
            File.WriteAllBytes(temp, bytes);
            if (File.Exists(path)) File.Replace(temp,path,null); else File.Move(temp,path);
        } finally { if(File.Exists(temp)) File.Delete(temp); }
        if (Digest(File.ReadAllBytes(path)) != Digest(bytes)) throw new IOException("Resource mismatch.");
    }
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string cls,string title);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] internal static extern bool SetProp(IntPtr h,string key,IntPtr value);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr GetProp(IntPtr h,string key);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h,int command);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [STAThread] static int Main(string[] args) {
        Testing=args.Length==1 && args[0]=="--verify";
        try {
            var meta=Text("config.txt").Replace("\r","").Split('\n');
            Id=meta[0]; Title=meta[1]; Cards=bool.Parse(meta[2]); Scene=meta[3]; FontMode=meta[4];
            if(Testing) Report=Path.Combine(Path.GetTempPath(),"desktop-glass-"+Process.GetCurrentProcess().Id+".json");
            if(Environment.OSVersion.Version.Build < 22000) throw new PlatformNotSupportedException("Windows 11 x64 required.");
            var key=Testing ? Guid.NewGuid().ToString("N") : Id;
            Home=Testing ? Path.Combine(Path.GetTempPath(),"dg-check-"+key) :
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"DesktopGlass",Id);
            bool first;
            using(var mutex=new Mutex(true,@"Local\DesktopGlass."+key,out first)) {
                if(!first) {
                    IntPtr h=FindWindow(null,Title);
                    if(h!=IntPtr.Zero && GetProp(h,Id)!=IntPtr.Zero){if(IsIconic(h))ShowWindow(h,9);SetForegroundWindow(h);}
                    return 0;
                }
                try{
                    byte[] dll=Read("WebView2Loader.dll");
                    // Windows keeps this native library mapped until process exit. Reuse one
                    // hash-specific probe loader instead of locking each disposable profile.
                    var nativeRoot=Testing ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"DesktopGlassBuild","probe") : Home;
                    Loader=Path.Combine(nativeRoot,"runtime",Digest(dll));
                    Directory.CreateDirectory(Loader);
                    Install(Path.Combine(Loader,"WebView2Loader.dll"),dll);
                    string notice=Path.Combine(Home,"licenses"); Directory.CreateDirectory(notice);
                    foreach(string name in Bundle.GetManifestResourceNames().Where(n=>n.StartsWith("license.")))
                        Install(Path.Combine(notice,name.Substring(8)),Read(name));
                    AppDomain.CurrentDomain.AssemblyResolve += (sender,e) =>
                        new AssemblyName(e.Name).Name=="Microsoft.Web.WebView2.Core" ?
                        Assembly.Load(Read("Microsoft.Web.WebView2.Core.dll")) : null;
                    Environment.SetEnvironmentVariable("WEBVIEW2_DEFAULT_BACKGROUND_COLOR","00000000");
                    Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
                    Start();
                }finally{mutex.ReleaseMutex();}
            }
        }catch(Exception ex){Fail(ex);}
        finally{
            if(Testing && Home!=null && Path.GetFileName(Home).StartsWith("dg-check-") &&
                String.Equals(Path.GetFullPath(Path.GetDirectoryName(Home)).TrimEnd('\\'),Path.GetFullPath(Path.GetTempPath()).TrimEnd('\\'),StringComparison.OrdinalIgnoreCase)){
                for(int n=0;n<40 && Directory.Exists(Home);n++){
                    try{Directory.Delete(Home,true);}
                    catch(IOException){Thread.Sleep(100);}
                    catch(UnauthorizedAccessException){Thread.Sleep(100);}
                }
            }
        }
        return ExitCode;
    }
    internal static void Fail(Exception ex) {
        ExitCode=1;
        if(Testing) File.WriteAllText(Report,new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(new {error=ex.ToString()}));
        else MessageBox.Show("请确认使用 Windows 11 x64 并已安装新版 WebView2 Runtime。\n"+ex.Message,Title,MessageBoxButtons.OK,MessageBoxIcon.Warning);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Start() { using(var app=new GlassWindow()) Application.Run(app); }
}
