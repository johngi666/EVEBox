using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Microsoft.Web.WebView2.Core;

namespace EVEBoxGlass
{
    sealed class SiteServer : IDisposable
    {
        public const string Origin = "https://desktop-glass.invalid/";
        public const string Chrome = Origin + "_dg/shell.html";

        readonly Dictionary<string, string> entries = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        const string Policy =
            "Content-Security-Policy: default-src 'self'; script-src 'self' 'unsafe-inline'; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; media-src 'self' blob: data:; font-src 'self' data:; frame-src 'self'; connect-src 'self'; worker-src 'none'; object-src 'none'; form-action 'none'; base-uri 'self'\r\n" +
            "Permissions-Policy: display-capture=(), camera=(), microphone=(), geolocation=()\r\n" +
            "Cache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\n";

        static readonly Dictionary<string, string> Types = new Dictionary<string, string>
        {
            {"html","text/html; charset=utf-8"},{"htm","text/html; charset=utf-8"},{"js","text/javascript"},{"mjs","text/javascript"},
            {"css","text/css"},{"json","application/json"},{"txt","text/plain"},{"svg","image/svg+xml"},
            {"jpeg","image/jpeg"},{"jpg","image/jpeg"},{"png","image/png"},{"webp","image/webp"},{"gif","image/gif"},
            {"ico","image/x-icon"},{"woff2","font/woff2"},{"woff","font/woff"},{"ttf","font/ttf"},{"otf","font/otf"},{"wasm","application/wasm"}
        };

        public SiteServer()
        {
            var asm = Assembly.GetExecutingAssembly();
            foreach (var n in asm.GetManifestResourceNames())
            {
                if (!n.StartsWith("site/", StringComparison.Ordinal)) continue;
                entries[n.Substring(5).Replace('\\', '/')] = n;
            }
        }

        public void Serve(CoreWebView2Environment env, CoreWebView2WebResourceRequestedEventArgs args)
        {
            var request = args.Request;
            if (request.Uri.StartsWith(Origin, StringComparison.Ordinal) && request.Method == "GET")
            {
                string key = Uri.UnescapeDataString(new Uri(request.Uri).AbsolutePath.Substring(1));
                if (key == "") key = "index.html";
                if (entries.TryGetValue(key, out string resName))
                {
                    string mime;
                    if (!Types.TryGetValue(Path.GetExtension(key).TrimStart('.').ToLowerInvariant(), out mime))
                        mime = "application/octet-stream";
                    using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(resName);
                    var ms = new MemoryStream();
                    if (s != null) s.CopyTo(ms);
                    if (key == "index.html")
                    {
                        // 等价于 Desktop Glass build.ps1 的注入：页面需要 glass.css 与 page.js 才能接入壳
                        string html = System.Text.Encoding.UTF8.GetString(ms.ToArray());
                        if (!html.Contains("/_dg/glass.css"))
                        {
                            const string links = "<link rel=\"stylesheet\" href=\"/_dg/glass.css\"><script src=\"/_dg/page.js\"></script>";
                            int idx = html.IndexOf("<head", StringComparison.OrdinalIgnoreCase);
                            if (idx >= 0)
                            {
                                int end = html.IndexOf('>', idx);
                                if (end >= 0) html = html.Insert(end + 1, links);
                            }
                            ms = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(html));
                        }
                    }
                    ms.Position = 0;
                    args.Response = env.CreateWebResourceResponse(ms, 200, "OK", Policy + "Content-Type: " + mime);
                    return;
                }
            }
            args.Response = env.CreateWebResourceResponse(new MemoryStream(), 404, "Not Found", Policy + "Content-Type: text/plain");
        }

        public void Dispose() { }
    }
}
