using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;

namespace EVEBoxGlass
{
    [ComImport, Guid("29E691FA-4567-4DCA-B319-D0F207EB6807"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ICompositorDesktopInterop
    {
        [PreserveSig] int CreateDesktopWindowTarget(IntPtr hwnd, [MarshalAs(UnmanagedType.Bool)] bool topmost, out IntPtr result);
        [PreserveSig] int EnsureOnThread(uint id);
    }

    /// <summary>
    /// Desktop Glass 风格的 HostBackdropBrush 合成层（.NET 8 移植版）。
    /// 桌面背景由 DWM 合成，不截屏、不读取其他窗口像素。
    /// 简化：未移植可调半径的高斯模糊效果，模糊由系统 BackdropBrush 决定（模糊滑杆 0 = 关闭模糊）。
    /// </summary>
    sealed class Backdrop : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)] struct QueueOptions { public int size, threadType, apartment; }
        [DllImport("CoreMessaging.dll")] static extern int CreateDispatcherQueueController(QueueOptions options, out IntPtr result);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int cb);
        [DllImport("dwmapi.dll")] internal static extern int DwmIsCompositionEnabled(out bool enabled);

        static IntPtr dispatcher;
        Compositor compositor;
        DesktopWindowTarget target;
        SpriteVisual surface;
        CompositionBackdropBrush source;

        public static int Set(IntPtr hwnd, int attr, int value) => DwmSetWindowAttribute(hwnd, attr, ref value, 4);

        public bool Active => target != null && target.Root != null && surface != null && surface.IsVisible && surface.Brush != null && surface.Opacity > 0;

        public void Attach(IntPtr window, IntPtr child)
        {
            if (dispatcher == IntPtr.Zero)
            {
                int hr = CreateDispatcherQueueController(new QueueOptions { size = 12, threadType = 2, apartment = 2 }, out dispatcher);
                Marshal.ThrowExceptionForHR(hr);
            }
            Marshal.ThrowExceptionForHR(Set(window, 17, 1));
            Set(child, 17, 1);

            compositor = new Compositor();
            IntPtr compositorUnknown = Marshal.GetIUnknownForObject(compositor);
            Guid iid = typeof(ICompositorDesktopInterop).GUID;
            Marshal.QueryInterface(compositorUnknown, ref iid, out IntPtr interopPtr);
            Marshal.Release(compositorUnknown);
            var interop = (ICompositorDesktopInterop)Marshal.GetObjectForIUnknown(interopPtr);
            Marshal.Release(interopPtr);

            Marshal.ThrowExceptionForHR(interop.CreateDesktopWindowTarget(child, true, out IntPtr raw));
            target = WinRT.MarshalInspectable<DesktopWindowTarget>.FromAbi(raw);
            source = compositor.CreateHostBackdropBrush();
            surface = compositor.CreateSpriteVisual();
            surface.Brush = source;
            surface.IsVisible = false;
            target.Root = surface;
        }

        public void Resize(int w, int h) { if (surface != null) surface.Size = new Vector2(w, h); }

        public void Render(bool show, int amount)
        {
            if (surface == null) return;
            surface.IsVisible = show && amount > 0;
            if (surface.IsVisible) surface.Opacity = 1f;
        }

        public void Dispose()
        {
            if (target != null) { target.Root = null; target.Dispose(); target = null; }
            if (surface != null) { surface.Dispose(); surface = null; }
            if (source != null) { source.Dispose(); source = null; }
            if (compositor != null) { compositor.Dispose(); compositor = null; }
        }
    }
}
