using System;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using EVEBox.Common.Config;
using EVEBox.Features.ConfigSync;

namespace EVEBoxGlass
{
    static class Program
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);

        [STAThread]
        static void Main()
        {
            using var mutex = new Mutex(true, @"Local\EVEBoxGlass", out bool first);
            if (!first)
            {
                IntPtr h = FindWindow(null, "EVE BOX");
                if (h != IntPtr.Zero) { if (IsIconic(h)) ShowWindow(h, 9); SetForegroundWindow(h); }
                return;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            // 配置目录：环境变量 > exe 目录（有 evesync_config.json 时）> 当前目录
            string configDir = Environment.GetEnvironmentVariable("EVEBOX_CONFIG_DIR");
            if (string.IsNullOrEmpty(configDir) || !Directory.Exists(configDir))
            {
                string exeDir = AppContext.BaseDirectory;
                configDir = File.Exists(Path.Combine(exeDir, "evesync_config.json"))
                    ? exeDir
                    : Environment.CurrentDirectory;
            }
            Directory.SetCurrentDirectory(configDir);

            // 与旧版 MainForm 启动时一致：把内置模板释放到 文档\EVE\templates
            try
            {
                EVEBox.OtherTools.TemplateImport.BuiltInTemplateResource.QueBaoDaoChu(
                    EVEBox.OtherTools.TemplateImport.BuiltInTemplateResource.MoBanGenMuLu,
                    (op, status, details) => { });
            }
            catch { }

            var configManager = new ConfigManager();
            var http = new HttpClient();
            var fileListService = new FileListService(
                http,
                configManager.GetLastServer(),
                (op, status, msg) => { },
                () => { });

            using var form = new GlassForm(configManager, fileListService, http);
            Application.Run(form);
        }
    }
}
