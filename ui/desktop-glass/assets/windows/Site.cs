using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using Microsoft.Web.WebView2.Core;

// Closed, static, memory-only origin. No local HTTP port, filesystem mapping or URL proxy.
sealed class Site : IDisposable {
    public const string Origin="https://desktop-glass.invalid/";
    public const string Chrome=Origin+"_dg/shell.html";
    readonly ZipArchive archive=new ZipArchive(new MemoryStream(Boot.Read("site.zip"),false),ZipArchiveMode.Read);
    readonly Dictionary<string,ZipArchiveEntry> entries=new Dictionary<string,ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
    const string Policy="Content-Security-Policy: default-src 'self'; script-src 'self' 'unsafe-inline'; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; media-src 'self' blob: data:; font-src 'self' data:; frame-src 'self'; connect-src 'self'; worker-src 'none'; object-src 'none'; form-action 'none'; base-uri 'self'\r\n"+
        "Permissions-Policy: display-capture=(), camera=(), microphone=(), geolocation=()\r\n"+
        "Cache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\n";
    static readonly Dictionary<string,string> Types=new Dictionary<string,string>{
        {"html","text/html; charset=utf-8"},{"htm","text/html; charset=utf-8"},{"js","text/javascript"},{"mjs","text/javascript"},
        {"css","text/css"},{"json","application/json"},{"txt","text/plain"},{"svg","image/svg+xml"},{"webmanifest","application/manifest+json"},
        {"jpeg","image/jpeg"},{"jpg","image/jpeg"},{"png","image/png"},{"webp","image/webp"},{"avif","image/avif"},{"gif","image/gif"},
        {"ico","image/x-icon"},{"woff2","font/woff2"},{"woff","font/woff"},{"ttf","font/ttf"},{"otf","font/otf"},{"wasm","application/wasm"},
        {"mp3","audio/mpeg"},{"mp4","video/mp4"},{"webm","video/webm"},{"wav","audio/wav"},{"ogg","audio/ogg"},{"vtt","text/vtt"}
    };
    public Site(){foreach(var e in archive.Entries)entries[e.FullName.Replace('\\','/')]=e;}
    public void Serve(CoreWebView2Environment env,CoreWebView2WebResourceRequestedEventArgs args){
        var request=args.Request;
        if(request.Uri.StartsWith(Origin,StringComparison.Ordinal) && request.Method=="GET"){
            string key=Uri.UnescapeDataString(new Uri(request.Uri).AbsolutePath.Substring(1));
            if(key=="")key="index.html";
            ZipArchiveEntry entry;
            if(entries.TryGetValue(key,out entry)){
                string mime;
                if(!Types.TryGetValue(Path.GetExtension(key).TrimStart('.').ToLowerInvariant(),out mime))mime="application/octet-stream";
                var body=new MemoryStream((int)entry.Length);
                using(var resource=entry.Open())resource.CopyTo(body);
                body.Position=0;
                args.Response=env.CreateWebResourceResponse(body,200,"OK",Policy+"Content-Type: "+mime);
                return;
            }
        }
        args.Response=env.CreateWebResourceResponse(new MemoryStream(),404,"Not Found",Policy+"Content-Type: text/plain");
    }
    public void Dispose(){archive.Dispose();}
}
