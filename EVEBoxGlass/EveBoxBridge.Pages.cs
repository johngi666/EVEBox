using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using EVEBox.App;
using EVEBox.Common.Config;
using EVEBox.Common.FolderLocator;
using EVEBox.Common.Shared;
using EVEBox.Features.ConfigScheme;
using EVEBox.Features.ConfigSync;
using EVEBox.Features.Logging;
using EVEBox.Features.ShipTags;
using EVEBox.OtherTools;
using EVEBox.OtherTools.ChatLog;
using EVEBox.OtherTools.ConfigSchemeImport;
using EVEBox.OtherTools.TemplateImport;
using EVEBox.OtherTools.SystemDistance;

namespace EVEBoxGlass
{
    public sealed partial class EveBoxBridge
    {
        readonly LogService logService = new LogService();
        readonly Dictionary<string, IReadOnlyList<SolarSystem>> systemCache = new Dictionary<string, IReadOnlyList<SolarSystem>>();
        readonly ChatLogService chatLogService = new ChatLogService(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "EVE", "logs", "Chatlogs"));

        bool TryHandleExtra(int id, string cmd, JsonElement data)
        {
            switch (cmd)
            {
                case "help": Reply(id, new { content = HelpText.Content }); return true;
                case "logs": Reply(id, new { logs = logService.GetLogs() }); return true;
                case "clearLogs": logService.Clear(); Reply(id, new { }); return true;
                case "appInfo": Reply(id, AppInfoInfo()); return true;
                case "checkUpdate": _ = Task.Run(() => CheckUpdate(id)); return true;
                case "pickFolder": PickFolder(id, Str(data, "title")); return true;
                case "pickFile": PickFile(id, Str(data, "title"), Str(data, "filter")); return true;
                case "openUrl": OpenUrl(id, data); return true;
                case "saveUserRemark": SaveUserRemark(id, data); return true;
                case "switchServer": SwitchServer(id, data); return true;
                case "setConfigFolder": SetConfigFolder(id, data); return true;
                case "syncSingle": _ = Task.Run(() => SyncSingle(id, data)); return true;
                case "syncAll": _ = Task.Run(() => SyncAll(id, data)); return true;
                case "chatLogScan": _ = Task.Run(() => ChatLogScan(id)); return true;
                case "chatLogExtract": _ = Task.Run(() => ChatLogExtract(id, data)); return true;
                case "chatLogCleanup": _ = Task.Run(() => ChatLogCleanup(id, data)); return true;
                case "chatLogOpenDir": ChatLogOpenDir(id); return true;
                case "distanceSearch": _ = Task.Run(() => DistanceSearch(id, data)); return true;
                case "distanceCalc": _ = Task.Run(() => DistanceCalc(id, data)); return true;
                case "schemeList": Reply(id, new { schemes = SchemeList() }); return true;
                case "schemeSwitch": _ = Task.Run(() => SchemeSwitch(id, data)); return true;
                case "schemeUpdate": _ = Task.Run(() => SchemeUpdate(id, data)); return true;
                case "schemeBackup": _ = Task.Run(() => SchemeBackup(id, data)); return true;
                case "schemeRestore": _ = Task.Run(() => SchemeRestore(id, data)); return true;
                case "schemeRemove": SchemeRemove(id, data); return true;
                case "schemeShow": SchemeShow(id, data); return true;
                case "schemeCreate": SchemeCreate(id, data); return true;
                case "schemeAdd": SchemeAdd(id, data); return true;
                case "templateList": TemplateList(id, data); return true;
                case "templateImport": TemplateImport(id, data); return true;
                case "templateOpenTarget": TemplateOpenTarget(id, data); return true;
                case "shipTagState": Reply(id, new { enabled = ShipTagTool.IsEnabled(configManager.Config.CachedPath ?? "") }); return true;
                case "shipTagToggle": ShipTagToggle(id, data); return true;
                case "savePrivacy": SavePrivacy(id, data); return true;
                default: return false;
            }
        }

        static string StrOr(JsonElement e, string name, string fallback)
        {
            string v = Str(e, name);
            return string.IsNullOrEmpty(v) ? fallback : v;
        }

        // ---------------- 信息 / 更新 ----------------

        object AppInfoInfo() => new
        {
            version = AppInfo.Version,
            notes = AppInfo.ReleaseNotes,
            date = AppInfo.ReleaseDate,
            gitee = AppInfo.GiteeUrl,
            github = AppInfo.GithubUrl,
            releases = AppInfo.ReleasesUrl
        };

        void CheckUpdate(int id)
        {
            try
            {
                string lastError = null;
                foreach (string url in AppInfo.UpdateCheckUrls)
                {
                    try
                    {
                        using var req = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Get, url);
                        req.Headers.TryAddWithoutValidation("User-Agent", "EVEBox/1.0");
                        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                        using var resp = http.SendAsync(req, cts.Token).GetAwaiter().GetResult();
                        if (!resp.IsSuccessStatusCode) { lastError = "HTTP " + (int)resp.StatusCode; continue; }
                        string json = resp.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                        using var doc = JsonDocument.Parse(json);
                        var root = doc.RootElement;
                        string remote = root.TryGetProperty("version", out var v) ? (v.GetString() ?? "") : "";
                        string downloadUrl = root.TryGetProperty("downloadUrl", out var d) ? (d.GetString() ?? "") : "";
                        string notes = root.TryGetProperty("notes", out var n) ? (n.GetString() ?? "") : "";
                        bool newer = VersionNumber.GengXin(remote, AppInfo.Version);
                        logService.Log("版本检查", "成功", "最新版本 " + remote);
                        Reply(id, new { latest = remote, current = AppInfo.Version, isNewer = newer, downloadUrl, notes });
                        return;
                    }
                    catch (Exception ex) { lastError = ex.Message; }
                }
                logService.Log("版本检查", "失败", lastError ?? "网络不可用");
                Error(id, "检查更新失败：" + (lastError ?? "网络不可用"));
            }
            catch (Exception ex) { Error(id, ex.Message); }
        }

        void OpenUrl(int id, JsonElement data)
        {
            try
            {
                string url = Str(data, "url");
                if (!(url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)))
                { Error(id, "只允许打开 http/https 链接"); return; }
                Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
                Reply(id, new { });
            }
            catch (Exception ex) { Error(id, ex.Message); }
        }

        void PickFolder(int id, string title)
        {
            try
            {
                using var dlg = new FolderBrowserDialog { Description = string.IsNullOrEmpty(title) ? "选择文件夹" : title };
                Reply(id, new { path = dlg.ShowDialog() == DialogResult.OK ? dlg.SelectedPath : "" });
            }
            catch (Exception ex) { Error(id, ex.Message); }
        }

        void PickFile(int id, string title, string filter)
        {
            try
            {
                using var dlg = new OpenFileDialog
                {
                    Title = string.IsNullOrEmpty(title) ? "选择文件" : title,
                    Filter = string.IsNullOrEmpty(filter) ? "所有文件|*.*" : filter
                };
                Reply(id, new { path = dlg.ShowDialog() == DialogResult.OK ? dlg.FileName : "" });
            }
            catch (Exception ex) { Error(id, ex.Message); }
        }

        // ---------------- 星系间距查询 ----------------

        void EnsureSystems(string serverName)
        {
            if (systemCache.ContainsKey(serverName)) return;
            SystemServer server = SystemServer.AnMingCheng(serverName);
            var source = new C3qSystemDataSource(server, http);
            source.LoadAsync(_ => { }).GetAwaiter().GetResult();
            systemCache[serverName] = source.Systems;
            try { configManager.SaveXingXiServer(server.Name); configManager.FlushSave(); } catch { }
        }

        void DistanceSearch(int id, JsonElement data)
        {
            try
            {
                string server = StrOr(data, "server", configManager.GetXingXiServer());
                string query = Str(data, "query");
                EnsureSystems(server);
                var systems = systemCache[server];
                var result = SystemSearch.Search(systems, query, 15)
                    .Select(s => new Dictionary<string, object>
                    {
                        ["id"] = s.Id, ["name"] = s.Name, ["security"] = s.Security
                    }).ToList();
                Reply(id, new { server = SystemServer.AnMingCheng(server).Name, systems = result });
            }
            catch (Exception ex) { Error(id, ex.Message); }
        }

        void DistanceCalc(int id, JsonElement data)
        {
            try
            {
                string server = StrOr(data, "server", configManager.GetXingXiServer());
                EnsureSystems(server);
                var systems = systemCache[server];
                int fromId = 0, toId = 0;
                if (data.ValueKind == JsonValueKind.Object)
                {
                    if (data.TryGetProperty("fromId", out var f) && f.ValueKind == JsonValueKind.Number) fromId = f.GetInt32();
                    if (data.TryGetProperty("toId", out var t) && t.ValueKind == JsonValueKind.Number) toId = t.GetInt32();
                }
                SolarSystem from = systems.FirstOrDefault(s => s.Id == fromId);
                SolarSystem to = systems.FirstOrDefault(s => s.Id == toId);
                if (from == null || to == null) { Error(id, "请从候选中选择有效的起点和终点星系。"); return; }
                if (from.Id == to.Id) { Error(id, "起点和终点是同一个星系。"); return; }
                double ly = SystemDistanceCalculator.JiSuanGuangNian(from, to);
                double mi = SystemDistanceCalculator.JiSuanMi(from, to);
                logService.Log("星系间距查询", "完成", $"{from.Name} → {to.Name}：{ly:0.##} 光年");
                Reply(id, new
                {
                    from = new { id = from.Id, name = from.Name, security = from.Security },
                    to = new { id = to.Id, name = to.Name, security = to.Security },
                    lightYears = ly
                });
            }
            catch (Exception ex) { Error(id, ex.Message); }
        }

        // ---------------- 配置方案管理 ----------------

        bool PrepareClientWrite(int id, bool force)
        {
            if (!EveClientGuard.IsClientRunning()) return true;
            if (!force) { Reply(id, new { needCloseClient = true }); return false; }
            EveClientGuard.KillAllClients();
            Thread.Sleep(1000);
            return true;
        }

        object SchemeList()
        {
            var schemes = configManager.Config.ConfigSchemes ?? new List<Scheme>();
            return schemes.OrderByDescending(s => s.LastUsedTime).ThenBy(s => s.Name)
                .Select(s => new Dictionary<string, object>
                {
                    ["id"] = s.Id,
                    ["name"] = s.Name,
                    ["folderPath"] = s.FolderPath,
                    ["description"] = s.Description ?? "",
                    ["createTime"] = s.CreateTime.ToString("yyyy-MM-dd HH:mm"),
                    ["lastUsed"] = s.LastUsedTime == default(DateTime) ? "" : s.LastUsedTime.ToString("yyyy-MM-dd HH:mm"),
                    ["exists"] = Directory.Exists(s.FolderPath)
                }).ToList();
        }

        Scheme FindScheme(string id)
        {
            var schemes = configManager.Config.ConfigSchemes ?? new List<Scheme>();
            return schemes.FirstOrDefault(s => s.Id == id);
        }

        void SaveSchemes()
        {
            configManager.Save();
            configManager.FlushSave();
        }

        static void CopyDirContents(string source, string dest)
        {
            if (!Directory.Exists(dest)) Directory.CreateDirectory(dest);
            foreach (string file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
            {
                string rel = Path.GetRelativePath(source, file);
                string target = Path.Combine(dest, rel);
                string dir = Path.GetDirectoryName(target);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.Copy(file, target, true);
            }
        }

        void SchemeSwitch(int id, JsonElement data)
        {
            try
            {
                bool force = Bool(data, "force");
                string schemeId = Str(data, "id");
                var scheme = FindScheme(schemeId);
                if (scheme == null) { Error(id, "方案不存在"); return; }
                string parent = configManager.Config.CachedPath ?? "";
                if (string.IsNullOrEmpty(parent) || !Directory.Exists(parent)) { Error(id, "父文件夹不存在"); return; }
                if (!Directory.Exists(scheme.FolderPath)) { Error(id, "方案文件夹不存在：" + scheme.Name); return; }
                if (!PrepareClientWrite(id, force)) return;
                CopyDirContents(scheme.FolderPath, parent);
                scheme.LastUsedTime = DateTime.Now;
                SaveSchemes();
                logService.Log("切换配置方案", "成功", scheme.Name);
                Reply(id, new { switched = true, name = scheme.Name });
            }
            catch (Exception ex) { Error(id, "切换失败: " + ex.Message); }
        }

        void SchemeUpdate(int id, JsonElement data)
        {
            try
            {
                bool force = Bool(data, "force");
                var scheme = FindScheme(Str(data, "id"));
                if (scheme == null) { Error(id, "方案不存在"); return; }
                string parent = configManager.Config.CachedPath ?? "";
                if (string.IsNullOrEmpty(parent) || !Directory.Exists(parent)) { Error(id, "父文件夹不存在"); return; }
                if (!Directory.Exists(scheme.FolderPath)) { Error(id, "方案文件夹不存在：" + scheme.Name); return; }
                if (!PrepareClientWrite(id, force)) return;
                CopyDirContents(parent, scheme.FolderPath);
                scheme.LastUsedTime = DateTime.Now;
                SaveSchemes();
                logService.Log("更新配置方案", "成功", scheme.Name);
                Reply(id, new { updated = true, name = scheme.Name });
            }
            catch (Exception ex) { Error(id, "更新失败: " + ex.Message); }
        }

        void SchemeBackup(int id, JsonElement data)
        {
            try
            {
                var scheme = FindScheme(Str(data, "id"));
                if (scheme == null) { Error(id, "方案不存在"); return; }
                if (!Directory.Exists(scheme.FolderPath)) { Error(id, "方案文件夹不存在：" + scheme.Name); return; }
                string desktop = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
                string backupPath = Path.Combine(desktop, $"{scheme.Name}_Backup_{DateTime.Now:yyyyMMdd_HHmmss}");
                CopyDirContents(scheme.FolderPath, backupPath);
                logService.Log("备份配置方案", "成功", backupPath);
                Reply(id, new { backupPath = backupPath });
            }
            catch (Exception ex) { Error(id, "备份失败: " + ex.Message); }
        }

        void SchemeRestore(int id, JsonElement data)
        {
            try
            {
                bool force = Bool(data, "force");
                var scheme = FindScheme(Str(data, "id"));
                if (scheme == null) { Error(id, "方案不存在"); return; }
                string path = Str(data, "path");
                if (string.IsNullOrEmpty(path) || !Directory.Exists(path)) { Error(id, "备份文件夹不存在"); return; }
                if (!PrepareClientWrite(id, force)) return;
                CopyDirContents(path, scheme.FolderPath);
                logService.Log("还原配置方案", "成功", scheme.Name);
                Reply(id, new { restored = true, name = scheme.Name });
            }
            catch (Exception ex) { Error(id, "还原失败: " + ex.Message); }
        }

        void SchemeRemove(int id, JsonElement data)
        {
            try
            {
                string schemeId = Str(data, "id");
                var list = configManager.Config.ConfigSchemes ?? new List<Scheme>();
                var scheme = list.FirstOrDefault(s => s.Id == schemeId);
                if (scheme == null) { Error(id, "方案不存在"); return; }
                list.Remove(scheme);
                configManager.Config.ConfigSchemes = list;
                SaveSchemes();
                logService.Log("移除配置方案", "成功", scheme.Name);
                Reply(id, new { removed = true, name = scheme.Name });
            }
            catch (Exception ex) { Error(id, ex.Message); }
        }

        void SchemeShow(int id, JsonElement data)
        {
            try
            {
                var scheme = FindScheme(Str(data, "id"));
                if (scheme == null) { Error(id, "方案不存在"); return; }
                if (!Directory.Exists(scheme.FolderPath)) { Error(id, "方案文件夹不存在：" + scheme.Name); return; }
                Process.Start(new ProcessStartInfo { FileName = "explorer.exe", Arguments = "\"" + scheme.FolderPath + "\"", UseShellExecute = true });
                Reply(id, new { });
            }
            catch (Exception ex) { Error(id, ex.Message); }
        }

        void SchemeCreate(int id, JsonElement data)
        {
            try
            {
                string name = Str(data, "name").Trim();
                string parent = configManager.Config.CachedPath ?? "";
                if (string.IsNullOrEmpty(parent) || !Directory.Exists(parent)) { Error(id, "父文件夹不存在"); return; }
                if (string.IsNullOrEmpty(name) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) { Error(id, "方案名称包含非法字符"); return; }
                string root = Directory.GetParent(parent)?.FullName;
                if (string.IsNullOrEmpty(root)) { Error(id, "无法定位服务器配置根目录"); return; }
                string folder = Path.Combine(root, name);
                if (Directory.Exists(folder) || File.Exists(folder)) { Error(id, "同名文件夹已存在: " + name); return; }
                Directory.CreateDirectory(folder);
                var list = configManager.Config.ConfigSchemes ?? new List<Scheme>();
                string schemeName = name;
                int n = 2;
                while (list.Any(s => string.Equals(s.Name, schemeName, StringComparison.OrdinalIgnoreCase))) { schemeName = name + " (" + n + ")"; n++; }
                var scheme = new Scheme { Name = schemeName, FolderPath = folder };
                list.Add(scheme);
                configManager.Config.ConfigSchemes = list;
                SaveSchemes();
                logService.Log("创建配置方案", "成功", schemeName);
                Reply(id, new { created = true, name = schemeName, folderPath = folder });
            }
            catch (Exception ex) { Error(id, ex.Message); }
        }

        void SchemeAdd(int id, JsonElement data)
        {
            try
            {
                string path = Str(data, "path");
                if (string.IsNullOrEmpty(path) || !Directory.Exists(path)) { Error(id, "文件夹不存在"); return; }
                var list = configManager.Config.ConfigSchemes ?? new List<Scheme>();
                if (list.Any(s => string.Equals(s.FolderPath, path, StringComparison.OrdinalIgnoreCase))) { Error(id, "该文件夹已添加"); return; }
                string name = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                string schemeName = name;
                int n = 2;
                while (list.Any(s => string.Equals(s.Name, schemeName, StringComparison.OrdinalIgnoreCase))) { schemeName = name + " (" + n + ")"; n++; }
                var scheme = new Scheme { Name = schemeName, FolderPath = path };
                list.Add(scheme);
                configManager.Config.ConfigSchemes = list;
                SaveSchemes();
                logService.Log("添加配置方案", "成功", schemeName);
                Reply(id, new { added = true, name = schemeName });
            }
            catch (Exception ex) { Error(id, ex.Message); }
        }

        // ---------------- 模板导入（种菜/装配/总览/配置方案） ----------------

        class TemplateModule
        {
            public string Module, Title, Desc, TargetFolder, Filter, BuiltinFolder, Hint, FileDesc;
            public bool IsFolder, IsSchemeImport;
        }

        TemplateModule GetModule(string module)
        {
            string eve = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "EVE");
            switch (module)
            {
                case "PlantingTemplate":
                    return new TemplateModule
                    {
                        Module = module, Title = "种菜模板导入",
                        Desc = "行星开发（种菜）模板导入到 Documents\\EVE\\PlanetaryInteractionTemplates。内置模板为文件夹形式：一个文件夹内可放多个 json，导入时整包复制。",
                        TargetFolder = Path.Combine(eve, "PlanetaryInteractionTemplates"),
                        BuiltinFolder = EVEBox.OtherTools.PlantingTemplate.PlantingTemplateView.NeiZhiMoBanMuLu,
                        Filter = "*.json", IsFolder = true, Hint = "导入后请在游戏内打开行星开发界面刷新。", FileDesc = "JSON"
                    };
                case "FittingPlan":
                    return new TemplateModule
                    {
                        Module = module, Title = "装配方案导入",
                        Desc = "装配方案（XML）导入到 Documents\\EVE\\fittings，导入后在游戏内装配窗口即可选用。",
                        TargetFolder = Path.Combine(eve, "fittings"),
                        BuiltinFolder = EVEBox.OtherTools.FittingPlan.FittingPlanView.NeiZhiMoBanMuLu,
                        Filter = "*.xml", IsFolder = false, Hint = "导入后请在游戏内打开装配窗口刷新。", FileDesc = "XML"
                    };
                case "OverviewTemplate":
                    return new TemplateModule
                    {
                        Module = module, Title = "总览模板导入",
                        Desc = "总览（YAML）模板导入到 Documents\\EVE\\Overview，游戏不会自动套用，导入后需在游戏内手动添加该总览。",
                        TargetFolder = Path.Combine(eve, "Overview"),
                        BuiltinFolder = EVEBox.OtherTools.OverviewTemplate.OverviewTemplateView.NeiZhiMoBanMuLu,
                        Filter = "*.yaml", IsFolder = false, Hint = "导入后请在游戏内手动添加该总览（总览设置 → 导入）。", FileDesc = "YAML"
                    };
                case "ConfigSchemeImport":
                    return new TemplateModule
                    {
                        Module = module, Title = "配置方案导入",
                        Desc = "方案包 = 一个文件夹，里面放一个 char 文件和一个 user 文件。导入时用包里的这两个文件，克隆替换所选服务器 settings_Default 下的全部同类型文件，替换后该服务器下所有角色共用这套配置。",
                        TargetFolder = configManager.Config.CachedPath ?? "",
                        BuiltinFolder = EVEBox.OtherTools.ConfigSchemeImport.ConfigSchemeImportView.NeiZhiMoBanMuLu,
                        Filter = "*.dat", IsFolder = true, Hint = "请在游戏内切换一次角色或重新登录，让配置生效。", FileDesc = "配置方案包",
                        IsSchemeImport = true
                    };
                default: return null;
            }
        }

        void TemplateList(int id, JsonElement data)
        {
            try
            {
                var m = GetModule(Str(data, "module"));
                if (m == null) { Error(id, "未知模板模块"); return; }
                if (m.IsSchemeImport)
                {
                    var svc = new ConfigSchemeImportService(m.BuiltinFolder);
                    var items = svc.LieChuNeiZhiFangAn().Select(x => new Dictionary<string, object>
                    {
                        ["name"] = x.MingCheng, ["path"] = x.LuJing, ["summary"] = x.ZhaiYao
                    }).ToList();
                    Reply(id, new
                    {
                        module = m.Module, title = m.Title, desc = m.Desc, targetFolder = m.TargetFolder,
                        builtinFolder = m.BuiltinFolder, isFolder = true, hint = m.Hint, fileDesc = m.FileDesc, filter = m.Filter,
                        builtin = items, targetFiles = new List<string>()
                    });
                    return;
                }
                var service = new TemplateImportService(m.TargetFolder, m.Filter, m.BuiltinFolder, m.IsFolder);
                var builtin = service.ListBuiltinItems().Select(x => new Dictionary<string, object>
                {
                    ["name"] = x.MingCheng, ["isFolder"] = x.ShiWenJianJia, ["path"] = x.LuJing
                }).ToList();
                Reply(id, new
                {
                    module = m.Module, title = m.Title, desc = m.Desc, targetFolder = service.TargetFolder,
                    builtinFolder = m.BuiltinFolder, isFolder = m.IsFolder, hint = m.Hint, fileDesc = m.FileDesc, filter = m.Filter,
                    builtin, targetFiles = service.ListTargetFiles()
                });
            }
            catch (Exception ex) { Error(id, ex.Message); }
        }

        void TemplateImport(int id, JsonElement data)
        {
            try
            {
                var m = GetModule(Str(data, "module"));
                if (m == null) { Error(id, "未知模板模块"); return; }
                string source = Str(data, "source");
                string builtinName = Str(data, "builtinName");
                if (m.IsSchemeImport)
                {
                    bool force = Bool(data, "force");
                    if (string.IsNullOrEmpty(source) && !string.IsNullOrEmpty(builtinName))
                        source = Path.Combine(m.BuiltinFolder, builtinName);
                    if (string.IsNullOrEmpty(source) || !Directory.Exists(source)) { Error(id, "方案包文件夹不存在"); return; }
                    if (string.IsNullOrEmpty(m.TargetFolder) || !Directory.Exists(m.TargetFolder)) { Error(id, "目标文件夹无效"); return; }
                    if (!PrepareClientWrite(id, force)) return;
                    var svc = new ConfigSchemeImportService(m.BuiltinFolder);
                    var result = svc.YingYong(source, m.TargetFolder, line => logService.Log("配置方案导入", line, ""));
                    logService.Log("配置方案导入", "完成", "覆盖 " + result.TiHuanShu + "，新增 " + result.XinZengShu + "，跳过 " + result.TiaoGuoShu);
                    Reply(id, new
                    {
                        imported = true,
                        replaced = result.TiHuanShu,
                        added = result.XinZengShu,
                        skipped = result.TiaoGuoShu,
                        message = (result.ChengGong ? "导入完成：覆盖 " + result.TiHuanShu + " 个，新增 " + result.XinZengShu + " 个，跳过 " + result.TiaoGuoShu + " 个。"
                            : "没有文件落到目标文件夹（覆盖 0，新增 0，跳过 " + result.TiaoGuoShu + " 个）。")
                            + (result.TiaoGuoShu > 0 ? "\n有文件被占用（一般是 EVE 正在运行锁定的），关掉游戏再导入一次即可。" : "\n" + m.Hint)
                    });
                    return;
                }
                var service = new TemplateImportService(m.TargetFolder, m.Filter, m.BuiltinFolder, m.IsFolder);
                if (string.IsNullOrEmpty(source) && !string.IsNullOrEmpty(builtinName))
                {
                    var item = service.ListBuiltinItems().FirstOrDefault(x => x.MingCheng == builtinName);
                    source = item?.LuJing;
                }
                if (string.IsNullOrEmpty(source)) { Error(id, "模板不存在"); return; }
                int count = service.Import(source, line => logService.Log(m.Title, line, ""));
                logService.Log(m.Title, "成功", $"导入 {count} 个文件");
                Reply(id, new
                {
                    imported = true, count,
                    message = count == 0 ? $"没有找到 {m.Filter} 模板文件。" : $"已导入「{Path.GetFileName(source)}」，共 {count} 个文件。\n{m.Hint}",
                    targetFiles = service.ListTargetFiles()
                });
            }
            catch (Exception ex) { Error(id, "导入失败：" + ex.Message); }
        }

        void TemplateOpenTarget(int id, JsonElement data)
        {
            try
            {
                var m = GetModule(Str(data, "module"));
                if (m == null) { Error(id, "未知模板模块"); return; }
                string folder = m.TargetFolder;
                if (!string.IsNullOrEmpty(folder) && Directory.Exists(folder))
                    Process.Start(new ProcessStartInfo { FileName = "explorer.exe", Arguments = "\"" + folder + "\"", UseShellExecute = true });
                Reply(id, new { });
            }
            catch (Exception ex) { Error(id, ex.Message); }
        }

        // ---------------- 配置同步写入 ----------------

        void SaveUserRemark(int id, JsonElement data)
        {
            try
            {
                string uid = Str(data, "id");
                string remark = Str(data, "remark");
                if (string.IsNullOrEmpty(uid)) { Error(id, "缺少用户ID"); return; }
                configManager.SaveUserRemark(uid, remark);
                configManager.FlushSave();
                string trimmed = remark.Trim();
                logService.Log("用户备注", string.IsNullOrEmpty(trimmed) ? "删除" : "更新", uid + " → " + trimmed);
                Reply(id, new { remark = trimmed });
            }
            catch (Exception ex) { Error(id, ex.Message); }
        }

        void SwitchServer(int id, JsonElement data)
        {
            try
            {
                string server = Str(data, "server");
                if (!ServerInfo.All.Any(s => s.DisplayName == server)) { Error(id, "未知服务器"); return; }

                var finder = new ConfigFolderFinder(ServerInfo.ToKeywordMap(), null, null);
                string path = Str(data, "path");
                string found = null;
                if (!string.IsNullOrEmpty(path) && Directory.Exists(path))
                {
                    if (!finder.IsValidFolder(path)) { Error(id, "选择的文件夹不是有效的EVE配置文件夹"); return; }
                    found = path;
                }
                else
                {
                    found = finder.QuickFind(server);
                }
                // 只有真正找到文件夹才切换服务器；找不到时不能先把 LastServer 改掉（否则会和旧文件夹不一致）
                if (string.IsNullOrEmpty(found)) { Reply(id, new { found = false, server }); return; }
                ServerInfo folderServer = ServerInfo.GetByFolderPath(found);
                string actualServer = folderServer != null ? folderServer.DisplayName : server;
                configManager.SaveLastServer(actualServer);
                configManager.SaveCachedPath(found);
                configManager.FlushSave();
                fileListService.UpdateServer(actualServer);
                logService.Log("切换服务器", "成功找到配置", found);
                Reply(id, new { found = true, server, folder = found });
            }
            catch (Exception ex) { Error(id, "切换失败：" + ex.Message); }
        }

        void SetConfigFolder(int id, JsonElement data)
        {
            try
            {
                string path = Str(data, "path");
                if (string.IsNullOrEmpty(path) || !Directory.Exists(path)) { Error(id, "文件夹不存在"); return; }
                var finder = new ConfigFolderFinder(ServerInfo.ToKeywordMap(), null, null);
                if (!finder.IsValidFolder(path)) { Error(id, "选择的文件夹不是有效的EVE配置文件夹"); return; }
                string server = Str(data, "server");
                // 文件夹路径能判断服务器时以路径为准，避免选错服务器导致角色名查询用了别的数据源
                ServerInfo folderServer = ServerInfo.GetByFolderPath(path);
                if (folderServer != null)
                {
                    server = folderServer.DisplayName;
                }
                if (!string.IsNullOrEmpty(server) && ServerInfo.All.Any(s => s.DisplayName == server))
                {
                    configManager.SaveLastServer(server);
                    fileListService.UpdateServer(server);
                }
                configManager.SaveCachedPath(path);
                configManager.FlushSave();
                logService.Log("手动选择文件夹", "成功", path);
                Reply(id, new { folder = path, server = configManager.GetLastServer() });
            }
            catch (Exception ex) { Error(id, ex.Message); }
        }

        void SyncSingle(int id, JsonElement data)
        {
            try
            {
                bool force = Bool(data, "force");
                string fileName = Str(data, "fileName");
                var targetNames = new List<string>();
                if (data.ValueKind == JsonValueKind.Object && data.TryGetProperty("targetFiles", out var tEl) && tEl.ValueKind == JsonValueKind.Array)
                    foreach (var x in tEl.EnumerateArray()) if (x.ValueKind == JsonValueKind.String) targetNames.Add(x.GetString());
                string folder = configManager.Config.CachedPath ?? "";
                if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) { Error(id, "请先选择有效的EVE配置文件夹"); return; }
                if (string.IsNullOrEmpty(fileName) || fileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || targetNames.Count == 0)
                { Error(id, "同步参数无效"); return; }
                string source = Path.Combine(folder, fileName);
                if (!File.Exists(source)) { Error(id, "源文件不存在：" + fileName); return; }
                var targetPaths = new List<string>();
                foreach (var t in targetNames)
                {
                    if (string.IsNullOrEmpty(t) || t.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || t == fileName) continue;
                    string p = Path.Combine(folder, t);
                    if (File.Exists(p)) targetPaths.Add(p);
                }
                if (targetPaths.Count == 0) { Error(id, "没有可同步的目标文件"); return; }
                if (!PrepareClientWrite(id, force)) return;
                var sync = new SyncService(fileSyncManager, null, (op, status, details) => logService.Log(op, status, details));
                int count = sync.CopyFileToTargets(source, targetPaths, fileName.StartsWith("core_user_") ? "同步用户文件" : "同步角色文件");
                logService.Log("单文件同步", "完成", fileName + " → " + count + " 个目标");
                Reply(id, new { count, total = targetPaths.Count, message = "同步完成，共同步 " + count + " 个文件" });
            }
            catch (Exception ex) { logService.Log("单文件同步", "失败", ex.Message); Error(id, "同步失败：" + ex.Message); }
        }

        void SyncAll(int id, JsonElement data)
        {
            try
            {
                bool force = Bool(data, "force");
                string folder = configManager.Config.CachedPath ?? "";
                if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) { Error(id, "请先选择有效的EVE配置文件夹"); return; }
                var inventory = new SyncCore().Inventory(folder);
                if (!inventory.CanSync) { Error(id, inventory.Message); return; }
                if (!PrepareClientWrite(id, force)) return;
                fileSyncManager.FullSync(folder, folder, msg => logService.Log("快捷覆盖", msg, ""));
                logService.Log("快捷覆盖", "完成", folder);
                Reply(id, new { message = "完整覆盖完成！" });
            }
            catch (Exception ex) { logService.Log("快捷覆盖", "失败", ex.Message); Error(id, "覆盖失败：" + ex.Message); }
        }

        // ---------------- 查看聊天记录 ----------------

        void ChatLogScan(int id)
        {
            try
            {
                var chars = chatLogService.SaoMiao();
                var list = chars.Select(c => new Dictionary<string, object>
                {
                    ["id"] = c.Id,
                    ["name"] = c.MingCheng,
                    ["fileCount"] = c.WenJianShu,
                    ["channels"] = c.PinDaoBiao
                        .OrderByDescending(kv => kv.Value.Count).ThenBy(kv => kv.Key, StringComparer.CurrentCulture)
                        .Select(kv => (object)new Dictionary<string, object>
                        {
                            ["name"] = kv.Key,
                            ["count"] = kv.Value.Count,
                            ["files"] = kv.Value.Select(f => (object)new Dictionary<string, object>
                            {
                                ["name"] = f.WenJianMing,
                                ["sizeKb"] = Math.Round(f.DaXiao / 1024.0, 1),
                                ["time"] = f.BenDiShiJian.ToString("yyyy-MM-dd HH:mm")
                            }).ToList()
                        }).ToList()
                }).ToList();
                logService.Log("查看聊天记录", "扫描完成", chars.Count + " 个角色，" + chars.Sum(c => c.WenJianShu) + " 个日志文件");
                Reply(id, new { dir = chatLogService.RizhiMuLu, exists = chatLogService.MuLuCunZai, characters = list });
            }
            catch (Exception ex) { Error(id, "扫描失败：" + ex.Message); }
        }

        void ChatLogExtract(int id, JsonElement data)
        {
            try
            {
                string charId = Str(data, "charId");
                string channel = Str(data, "channel");
                DateTime from, to;
                if (!DateTime.TryParse(Str(data, "from"), out from) || !DateTime.TryParse(Str(data, "to"), out to))
                { Error(id, "时间段无效"); return; }
                var chars = chatLogService.SaoMiao();
                var ch = chars.FirstOrDefault(c => c.Id == charId);
                if (ch == null) { Error(id, "角色不存在，请重新扫描"); return; }
                if (!ch.PinDaoBiao.TryGetValue(channel, out var files)) { Error(id, "频道不存在，请重新扫描"); return; }
                var matched = ChatLogService.GuoLu(files, from, to);
                if (matched.Count == 0) { Error(id, "该时间段内没有匹配的日志文件"); return; }
                string output = ChatLogService.ZhiShuChuLuJing(ch.MingCheng, from, to);
                var result = chatLogService.HuiZong(output, ch, channel, from.Date, to.Date, matched);
                ChatLogService.DaKaiWenJian(result.ShuChuLuJing);
                logService.Log("查看聊天记录", "导出", $"[{ch.MingCheng}/{channel}] {from:yyyy-MM-dd}~{to:yyyy-MM-dd}：{result.WenJianShu} 个文件 / {result.TiaoShu} 条 → {result.ShuChuLuJing}");
                Reply(id, new
                {
                    fileCount = result.WenJianShu,
                    messageCount = result.TiaoShu,
                    bytes = result.ZiJieShu,
                    outputPath = result.ShuChuLuJing,
                    message = $"已汇总 {result.WenJianShu} 个文件 / {result.TiaoShu} 条消息，输出 {result.ZiJieShu / 1024.0 / 1024.0:0.##} MB，已用记事本打开：{result.ShuChuLuJing}"
                });
            }
            catch (Exception ex) { Error(id, "生成失败：" + ex.Message); }
        }

        void ChatLogCleanup(int id, JsonElement data)
        {
            try
            {
                int days = 90;
                if (data.ValueKind == JsonValueKind.Object && data.TryGetProperty("days", out var dEl) && dEl.ValueKind == JsonValueKind.Number)
                    days = dEl.GetInt32();
                var wanted = new HashSet<string>();
                if (data.ValueKind == JsonValueKind.Object && data.TryGetProperty("charIds", out var idsEl) && idsEl.ValueKind == JsonValueKind.Array)
                    foreach (var x in idsEl.EnumerateArray()) if (x.ValueKind == JsonValueKind.String) wanted.Add(x.GetString());
                var chars = chatLogService.SaoMiao();
                var selectedChars = wanted.Count == 0 ? chars : chars.Where(c => wanted.Contains(c.Id)).ToList();
                var selection = ChatLogCleanupCore.XuanZe(selectedChars, DateTime.Today, days);
                if (selection.Kong)
                {
                    Reply(id, new { deleted = 0, failed = 0, freedBytes = 0L, skipped = selection.TiaoGuoShu, selected = 0, message = "没有超过保留天数的日志文件。" });
                    return;
                }
                var result = ChatLogCleanupCore.QingLi(selection.WenJian);
                logService.Log("清理聊天记录", "完成", $"保留 {days} 天，清理 {result.ChengGongShu} 个，失败 {result.ShiBaiShu} 个，释放 {result.ShiFangZiJie / 1024.0 / 1024.0:0.##} MB");
                Reply(id, new
                {
                    deleted = result.ChengGongShu,
                    failed = result.ShiBaiShu,
                    freedBytes = result.ShiFangZiJie,
                    skipped = selection.TiaoGuoShu,
                    selected = selection.ShuLiang,
                    failedItems = result.ShiBaiXiang.Take(10).ToList(),
                    message = $"保留最近 {ChatLogCleanupCore.GuiFanBaoLiuTianShu(days)} 天：已清理 {result.ChengGongShu} 个文件（{result.ShiFangZiJie / 1024.0 / 1024.0:0.##} MB），失败 {result.ShiBaiShu} 个。"
                });
            }
            catch (Exception ex) { Error(id, "清理失败：" + ex.Message); }
        }

        void ChatLogOpenDir(int id)
        {
            try
            {
                if (!Directory.Exists(chatLogService.RizhiMuLu)) { Error(id, "日志目录不存在：" + chatLogService.RizhiMuLu); return; }
                Process.Start(new ProcessStartInfo { FileName = "explorer.exe", Arguments = "\"" + chatLogService.RizhiMuLu + "\"", UseShellExecute = true });
                Reply(id, new { });
            }
            catch (Exception ex) { Error(id, ex.Message); }
        }

        // ---------------- 舰船标签 / 隐私 ----------------

        void ShipTagToggle(int id, JsonElement data)
        {
            try
            {
                string folder = configManager.Config.CachedPath ?? "";
                if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) { Error(id, "请先选择有效的EVE配置文件夹"); return; }
                bool force = Bool(data, "force");
                if (!PrepareClientWrite(id, force)) return;
                bool enabled = !ShipTagTool.IsEnabled(folder);
                ShipTagTool.SetEnabled(folder, enabled);
                logService.Log("舰船标签", enabled ? "开启" : "关闭", Path.Combine(folder, "prefs.ini"));
                Reply(id, new { enabled });
            }
            catch (Exception ex) { Error(id, ex.Message); }
        }

        void SavePrivacy(int id, JsonElement data)
        {
            try
            {
                bool enabled = Bool(data, "enabled");
                configManager.SavePrivacyMode(enabled);
                configManager.FlushSave();
                logService.Log("隐私模式", enabled ? "开启" : "关闭", "");
                Reply(id, new { saved = true });
            }
            catch (Exception ex) { Error(id, ex.Message); }
        }
    }
}
