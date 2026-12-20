using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

// --verify only. A fresh profile, this window's DOM and compositor state. No desktop/image access.
sealed partial class GlassWindow {
    [DllImport("user32.dll")] static extern int GetGuiResources(IntPtr process,int flag);
    readonly List<double> ms=new List<double>();
    readonly List<double> previewMs=new List<double>();
    bool measuring,started;
    static double Round(double n){return Math.Round(n,4);}
    static int[] Counts(){
        GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();
        using(var p=Process.GetCurrentProcess())return new[]{GetGuiResources(p.Handle,0),GetGuiResources(p.Handle,1),p.HandleCount};
    }
    void Measure(string m){
        if(!measuring||m==null||!m.StartsWith("dg1:blur:")){Receive(m);return;}
        var w=Stopwatch.StartNew();Receive(m);ms.Add(Round(w.Elapsed.TotalMilliseconds));
    }
    Task<string> JS(string script){return core.ExecuteScriptAsync(script);}
    // Report the typeface that actually painted the window title, including device fallback.
    // Missing CDP font diagnostics must not prevent testing older runtimes.
    async Task<object> FontInfo(){
        try{
            await core.CallDevToolsProtocolMethodAsync("DOM.enable","{}");
            await core.CallDevToolsProtocolMethodAsync("CSS.enable","{}");
            var doc=json.Deserialize<Dictionary<string,object>>(await core.CallDevToolsProtocolMethodAsync("DOM.getDocument","{\"depth\":0}"));
            var root=(Dictionary<string,object>)doc["root"];
            var node=json.Deserialize<Dictionary<string,object>>(await core.CallDevToolsProtocolMethodAsync("DOM.querySelector",
                json.Serialize(new {nodeId=root["nodeId"],selector="#title"})));
            return json.DeserializeObject(await core.CallDevToolsProtocolMethodAsync("CSS.getPlatformFontsForNode",
                json.Serialize(new {nodeId=node["nodeId"]})));
        }catch{return null;}
    }
    async Task WaitJs(string expr){
        for(int i=0;i<130;i++){
            if(await JS("!!("+expr+")")=="true")return;
            await Task.Delay(35);
        }
        throw new TimeoutException(expr);
    }
    async Task Pointer(string kind,double x,double y,int buttons){
        await core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",
            json.Serialize(new {type=kind,x=x,y=y,button="left",buttons=buttons,clickCount=1}));
    }
    async Task Drag(int start,int end){
        var box=json.Deserialize<double[]>(await JS("(()=>{const r=document.querySelector('#blur').getBoundingClientRect();return [r.x+8,r.y+r.height/2,(r.width-16)/48]})()"));
        double x=box[0],y=box[1],k=box[2];
        await Pointer("mousePressed",x+start*k,y,1);
        int direction=Math.Sign(end-start);
        for(int i=start+direction;i!=end+direction;i+=direction){
            await Pointer("mouseMoved",x+i*k,y,1);
            await Task.Delay(14);
        }
        await Pointer("mouseReleased",x+end*k,y,0);
        for(int i=0;i<70&&(amount!=end||preview.Enabled||dragging);i++)await Task.Delay(18);
        await Task.Delay(120);
        if(amount!=end||preview.Enabled||dragging)throw new InvalidOperationException("Slider did not settle at "+end+"; got "+amount);
    }
    async Task<bool> SelectMode(string tone,bool flat){
        string mat=flat?"solid":"clear-glass";
        await JS("DesktopGlass.set('theme','"+tone+"');DesktopGlass.set('solid',"+(flat?"true":"false")+")");
        await WaitJs("DesktopGlass.state.theme==='"+tone+"' && DesktopGlass.state.requestedSolid==="+(flat?"true":"false"));
        await Task.Delay(160);
        return await JS("DesktopGlass.state.material")=="\""+mat+"\"";
    }
    async void Verify(){
        if(started)return;started=true;
        try{
            await WaitJs("window.DesktopGlass?.state && document.querySelector('iframe').contentDocument?.documentElement.dataset.dgPage && document.querySelector('iframe').contentDocument.readyState==='complete'");
            await JS("DesktopGlass.settings();DesktopGlass.set('transmission',100)");
            await WaitJs("DesktopGlass.state.transmission===100");
            await Task.Delay(480);
            object titleFonts=await FontInfo();
            bool dwm,ok=true;
            int hr=Backdrop.DwmIsCompositionEnabled(out dwm);
            var modes=new List<object>();
            foreach(var tone in new string[]{"light","dark"})foreach(bool flat in new[]{false,true}){
                bool matched=await SelectMode(tone,flat);
                var a=await JS(Boot.Text("audit.js"));
                if(a=="null")throw new Exception("Audit unavailable. Check page initialization.");
                var report=json.Deserialize<Dictionary<string,object>>(a);
                bool active=backdrop!=null && backdrop.Active;
                int alpha=controller.DefaultBackgroundColor.A;
                bool pass=matched && (bool)report["pass"] && alpha==(flat?255:0) &&
                    (string)report["theme"]==tone && (string)report["material"]==(flat?"solid":"clear-glass") &&
                    (flat?!active:active && hr==0 && dwm);
                if(Boot.FontMode!="system" && await JS("Array.from(document.querySelector('iframe').contentDocument.fonts).some(f=>f.family==='DGReading'&&f.status==='loaded')")!="true")pass=false;
                modes.Add(new {pass,active,alpha,report});ok&=pass;
            }
            bool glass=await SelectMode("light",false);
            object perf=null;
            bool? sceneCheck=null;
            if(glass&&backdrop!=null){
                if(Boot.Scene!=""){
                    await JS("DesktopGlass.set('scene',true)");
                    await WaitJs("DesktopGlass.state.scene && document.querySelector('#photo').naturalWidth>0");
                    await Drag(2,20);
                    await WaitJs("document.querySelector('#soft').style.filter==='blur(20px)'");
                    sceneCheck=!backdrop.Active;
                    await JS("DesktopGlass.set('scene',false)");
                    await WaitJs("!DesktopGlass.state.scene");
                    ok&=sceneCheck.Value&&backdrop.Active;
                }
                await Drag(4,12);
                // Prime both directions (including the first late WebView resource allocations).
                await Drag(26,2);
                await Task.Delay(950);
                var counts=new List<int[]>();counts.Add(Counts());
                int jobs=applied,vis=previews;
                measuring=true;
                for(int j=0;j<5;j++){
                    await Drag(j%2==0?2:26,j%2==0?26:2);
                    counts.Add(Counts());
                }
                measuring=false;
                await Task.Delay(380);counts.Add(Counts());
                double exact=Round(backdrop.Radius/dpi);
                var first=counts.First();var last=counts.Last();
                bool stable=last[0]<=first[0]+1&&last[1]<=first[1]+1&&last[2]<=first[2]+8;
                bool good=ms.Count>=60 && previews>vis && applied-jobs==5 && exact==26 && backdrop.Active &&
                    stable&&ms.Max()<16&&previewMs.Count>0&&previewMs.Max()<16;
                perf=new {pass=good,events=ms.Count,uiMean=Round(ms.DefaultIfEmpty().Average()),uiPeak=ms.DefaultIfEmpty().Max(),
                    previewMean=Round(previewMs.DefaultIfEmpty().Average()),previewPeak=previewMs.DefaultIfEmpty().Max(),previews=previews-vis,
                    exactCommits=applied-jobs,finalBlur=exact,stable,counts,order="GDI,USER,process handles",uiMs=ms};
                ok&=good;
            }else ok=false;
            await JS("document.querySelector('#done').click()");
            await Task.Delay(100);
            bool controls=await JS("document.querySelectorAll('.resize').length===8 && document.activeElement===document.querySelector('#gear') && getComputedStyle(document.querySelector('.drag')).getPropertyValue('-webkit-app-region')==='drag'")=="true";
            ok&=controls;
            int animations;
            bool spi=Spi(SPI_GETCLIENTAREAANIMATION,0,out animations,0);
            ok&=spi&&reduced==(animations==0);
            var actual=new {pass=ok,app=Boot.Id,engine,dwm,dpi,minWidth=MinimumSize.Width,minHeight=MinimumSize.Height,
                runtime=env.BrowserVersionString,controls,spi,reduced,forced,sceneCheck,font=Boot.FontMode,titleFonts,modes,perf};
            File.WriteAllText(Boot.Report,json.Serialize(actual));
            Boot.ExitCode=ok?0:2;
        }catch(Exception err){Boot.Fail(err);}
        finally{Close();}
    }
}
