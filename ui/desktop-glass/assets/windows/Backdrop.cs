using System;
using System.Runtime.InteropServices;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;
using System.Numerics;

[ComImport,Guid("29E691FA-4567-4DCA-B319-D0F207EB6807"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface ICompositorDesktopInterop {
    [PreserveSig] int CreateDesktopWindowTarget(IntPtr hwnd,[MarshalAs(UnmanagedType.Bool)]bool topmost,out IntPtr result);
    [PreserveSig] int EnsureOnThread(uint id);
}

// The desktop stays inside DWM. The process owns only a brush and a blur scalar.
sealed class Backdrop : IDisposable {
    [StructLayout(LayoutKind.Sequential)] struct QueueOptions { public int size,threadType,apartment; }
    [DllImport("CoreMessaging.dll")] static extern int CreateDispatcherQueueController(QueueOptions options,out IntPtr result);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int cb);
    [DllImport("dwmapi.dll")] internal static extern int DwmIsCompositionEnabled(out bool enabled);
    static IntPtr dispatcher;
    Compositor compositor;
    DesktopWindowTarget target;
    SpriteVisual surface;
    CompositionBackdropBrush source;
    CompositionEffectBrush blur;
    CompositionEffectFactory factory;
    public static int Set(IntPtr hwnd,int attr,int value){return DwmSetWindowAttribute(hwnd,attr,ref value,4);}
    public bool Active {get {return target!=null && target.Root!=null && surface.IsVisible && surface.Brush!=null && surface.Opacity>0;}}
    public float Radius {
        get {float value;blur.Properties.TryGetScalar("Glass.BlurAmount",out value);return value;}
    }
    public void Attach(IntPtr window,IntPtr child){
        if(dispatcher==IntPtr.Zero){
            var options=new QueueOptions{size=12,threadType=2,apartment=2};
            Marshal.ThrowExceptionForHR(CreateDispatcherQueueController(options,out dispatcher));
        }
        Marshal.ThrowExceptionForHR(Set(window,17,1));
        Set(child,17,1);
        compositor=new Compositor();
        IntPtr raw;
        Marshal.ThrowExceptionForHR(((ICompositorDesktopInterop)(object)compositor).CreateDesktopWindowTarget(child,true,out raw));
        try{target=(DesktopWindowTarget)Marshal.GetObjectForIUnknown(raw);}finally{Marshal.Release(raw);}
        source=compositor.CreateHostBackdropBrush();
        factory=compositor.CreateEffectFactory(new SoftBackdrop(),new string[]{"Glass.BlurAmount"});
        if(factory.ExtendedError!=null)throw factory.ExtendedError;
        blur=factory.CreateBrush();blur.SetSourceParameter("desktop",source);
        surface=compositor.CreateSpriteVisual();surface.Brush=blur;surface.IsVisible=false;target.Root=surface;
    }
    public void Resize(int w,int h){surface.Size=new Vector2(w,h);}
    public void Render(bool show,int amount,float scale,bool preview) {
        // Zero is a clear hole. HostBackdropBrush itself has a baseline diffusion.
        surface.IsVisible=show && amount>0;
        if (!surface.IsVisible) return;
        // The motion preview only changes compositor opacity. Exact sigma is coalesced after input.
        if (!preview) blur.Properties.InsertScalar("Glass.BlurAmount",Math.Min(250f,amount*scale));
        surface.Opacity=preview ? Math.Min(1f,.08f+amount/50f) : Math.Min(1f,amount/6f);
    }
    public void Dispose(){
        if(target!=null){target.Root=null;target.Dispose();target=null;}
        if(surface!=null){surface.Dispose();surface=null;}
        if(blur!=null){blur.Dispose();blur=null;}
        if(factory!=null){factory.Dispose();factory=null;}
        if(source!=null){source.Dispose();source=null;}
        if(compositor!=null){compositor.Dispose();compositor=null;}
    }
}
