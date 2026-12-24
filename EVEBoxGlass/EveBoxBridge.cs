using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using EVEBox.Common.Config;
using EVEBox.Common.Shared;
using EVEBox.Features.Backup;
using EVEBox.Features.ConfigSync;
using EVEBox.OtherTools;

namespace EVEBoxGlass
{
    /// <summary>
    /// EVE BOX 业务桥（.NET 8 版）：直接复用旧业务的 ConfigManager / FileListService / FileSyncManager /
    /// BackupCore / RecycleBin / ServerInfo。
    /// 通信：页面(iframe) -> shell.js -> 宿主 Receive("eb1:...") -> 本类 -> PostWebMessageAsJson
    /// </summary>
    public sealed partial class EveBoxBridge
    {
        readonly Action<string> send;
        readonly ConfigManager configManager;
        readonly FileListService fileListService;
        readonly FileSyncManager fileSyncManager = new FileSyncManager();
        readonly BackupCore backupCore = new BackupCore();
        readonly HttpClient http;
        readonly object sendLock = new object();
        readonly object nameResolveLock = new object();
        readonly HashSet<string> resolvingNames = new HashSet<string>(StringComparer.Ordinal);

        public EveBoxBridge(Action<string> send, ConfigManager configManager, FileListService fileListService, HttpClient http)
        {
            this.send = send;
            this.configManager = configManager;
            this.fileListService = fileListService;
            this.http = http;
        }

        public void Handle(string payload)
        {
            int id = 0; string cmd = ""; JsonElement data = default;
            try
            {
                using var doc = JsonDocument.Parse(payload);
                var root = doc.RootElement;
                if (root.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.Number) id = idEl.GetInt32();
                if (root.TryGetProperty("cmd", out var cmdEl)) cmd = cmdEl.GetString() ?? "";
                if (root.TryGetProperty("data", out var dataEl)) data = dataEl.Clone();
            }
            catch { return; }

            switch (cmd)
            {
                case "state": Reply(id, State()); break;
                case "scan": Reply(id, Scan()); break;
                case "refreshCharNames": _ = Task.Run(async () => await RefreshCharNamesAsync(id)); break;
                case "openFolder": OpenFolder(id); break;
                case "status": _ = Task.Run(async () => Reply(id, await StatusAsync())); break;
                case "backupList": Reply(id, BackupList()); break;
                case "backupSingleFile": _ = Task.Run(() => BackupSingleFile(id, data)); break;
                case "backupNow": _ = Task.Run(() => BackupNow(id)); break;
                case "restoreBackup": _ = Task.Run(() => RestoreBackup(id, data)); break;
                case "deleteBackup": _ = Task.Run(() => DeleteBackup(id, data)); break;
                case "deleteAllBackups": _ = Task.Run(() => DeleteAllBackups(id)); break;
                case "saveBackupRemark": SaveBackupRemark(id, data); break;
                case "showBackup": ShowBackup(id, data); break;
                default: if (!TryHandleExtra(id, cmd, data)) Error(id, "未知命令: " + cmd); break;
            }
        }

        static string Str(JsonElement e, string name)
        {
            if (e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String)
                return v.GetString() ?? "";
            return "";
        }

        static bool Bool(JsonElement e, string name)
        {
            if (e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) &&
                (v.ValueKind == JsonValueKind.True || v.ValueKind == JsonValueKind.False))
                return v.GetBoolean();
            return false;
        }

        void Reply(int id, object result) => Send(JsonSerializer.Serialize(new { eb = 1, id = id, ok = true, result }));
        void Error(int id, string message) => Send(JsonSerializer.Serialize(new { eb = 1, id = id, ok = false, error = message ?? "" }));

        void Send(string json)
        {
            lock (sendLock)
            {
                try { send(json); } catch { }
            }
        }

        object State()
        {
            var cfg = configManager.Config;
            // 文件夹所属服务器优先：修正历史配置里 LastServer 与实际文件夹不一致的情况
            ServerInfo folderServer = ServerInfo.GetByFolderPath(cfg.CachedPath ?? "");
            if (folderServer != null && configManager.GetLastServer() != folderServer.DisplayName)
            {
                configManager.SaveLastServer(folderServer.DisplayName);
                fileListService.UpdateServer(folderServer.DisplayName);
            }
            return new Dictionary<string, object>
            {
                ["folder"] = cfg.CachedPath ?? "",
                ["backupPath"] = configManager.GetBackupPath(),
                ["server"] = configManager.GetLastServer(),
                ["xingXiServer"] = configManager.GetXingXiServer(),
                ["privacy"] = configManager.GetPrivacyMode(),
                ["darkMode"] = cfg.UseDarkMode,
                ["configFound"] = File.Exists(Path.Combine(Directory.GetCurrentDirectory(), "evesync_config.json")),
                ["servers"] = new[] { ServerInfo.Infinity.DisplayName, ServerInfo.Serenity.DisplayName, ServerInfo.Tranquility.DisplayName }
            };
        }

        object Scan()
        {
            string folder = configManager.Config.CachedPath ?? "";
            var (users, chars) = fileListService.ScanFolder(folder);
            var remarks = configManager.GetUserRemarks() ?? new Dictionary<string, string>();
            var userList = users.Select(u => new Dictionary<string, object>
            {
                ["id"] = u.UserId,
                ["remark"] = remarks.TryGetValue(u.UserId, out var r) ? (r ?? "") : "",
                ["fileName"] = u.FileName,
                ["time"] = u.ModifyTime.ToString("MM-dd HH:mm")
            }).ToList();
            // 缓存里没有名字的角色：先显示“查询中...”，后台联网查 ESI 角色名，查到后通过 charNames 事件推给页面
            var missingIds = chars
                .Where(c => string.IsNullOrEmpty(c.CharacterName) || c.CharacterName == c.CharacterId)
                .Select(c => c.CharacterId)
                .Distinct()
                .ToList();
            var missingSet = new HashSet<string>(missingIds, StringComparer.Ordinal);
            var charList = chars.Select(c => new Dictionary<string, object>
            {
                ["id"] = c.CharacterId,
                ["name"] = missingSet.Contains(c.CharacterId) ? "查询中..." : c.CharacterName,
                ["fileName"] = c.FileName,
                ["time"] = c.ModifyTime.ToString("MM-dd HH:mm")
            }).ToList();
            if (missingIds.Count > 0) StartNameResolution(missingIds, folder);
            return new Dictionary<string, object> { ["folder"] = folder, ["users"] = userList, ["chars"] = charList };
        }

        async Task RefreshCharNamesAsync(int id)
        {
            try
            {
                string folder = configManager.Config.CachedPath ?? "";
                var (_, chars) = fileListService.ScanFolder(folder);
                var ids = chars.Select(c => c.CharacterId).Distinct().ToList();
                var names = new Dictionary<string, string>();
                var failed = new List<string>();
                if (ids.Count > 0)
                {
                    // 强制刷新：忽略缓存重新联网查询（失败的角色保留旧缓存名，不被清空）
                    ServerInfo folderServer = ServerInfo.GetByFolderPath(folder);
                    var got = await fileListService.BatchQueryCharacterNamesAsync(ids, (cid, name) => { }, folderServer, true);
                    foreach (var cid in ids)
                    {
                        if (got.TryGetValue(cid, out var n) && !string.IsNullOrEmpty(n) && n != cid) names[cid] = n;
                        else failed.Add(cid);
                    }
                    if (names.Count > 0) configManager.Save();
                }
                logService.Log("查询角色名", "强制刷新", $"成功 {names.Count} 个，失败 {failed.Count} 个");
                Reply(id, new { folder = folder, names = names, failed = failed });
            }
            catch (Exception ex) { Error(id, ex.Message); }
        }

        void StartNameResolution(List<string> ids, string folder)
        {
            List<string> toQuery;
            lock (nameResolveLock)
            {
                toQuery = ids.Where(x => !resolvingNames.Contains(x)).ToList();
                foreach (var id in toQuery) resolvingNames.Add(id);
            }
            if (toQuery.Count == 0) return;
            logService.Log("查询角色名", $"开始查询 {toQuery.Count} 个角色", "");
            Task.Run(async () =>
            {
                var failed = new List<string>();
                try
                {
                    // 角色名按当前配置文件夹所属服务器查询（v6.21.1：LastServer 可能与文件夹不一致）
                    ServerInfo folderServer = ServerInfo.GetByFolderPath(folder);
                    await fileListService.BatchQueryCharacterNamesAsync(toQuery, (cid, name) => { }, folderServer);
                    foreach (var id in toQuery)
                    {
                        string n = CharacterCacheManager.GetCachedName(id);
                        if (!string.IsNullOrEmpty(n) && n != id) continue;
                        failed.Add(id);
                    }
                    configManager.Save();
                }
                catch
                {
                    failed = toQuery.ToList();
                }
                finally
                {
                    var names = new Dictionary<string, string>();
                    foreach (var id in toQuery)
                    {
                        if (failed.Contains(id)) continue;
                        string n = CharacterCacheManager.GetCachedName(id);
                        if (!string.IsNullOrEmpty(n)) names[id] = n;
                    }
                    logService.Log("查询角色名", $"查询完成：成功 {names.Count} 个，失败 {failed.Count} 个", "");
                    lock (nameResolveLock) { foreach (var id in toQuery) resolvingNames.Remove(id); }
                    Send(JsonSerializer.Serialize(new
                    {
                        eb = 1,
                        @event = "charNames",
                        result = new { folder = folder, names = names, failed = failed }
                    }));
                }
            });
        }

        void OpenFolder(int id)
        {
            try
            {
                string folder = configManager.Config.CachedPath ?? "";
                if (Directory.Exists(folder))
                {
                    Process.Start(new ProcessStartInfo { FileName = "explorer.exe", Arguments = "\"" + folder + "\"", UseShellExecute = true });
                    logService.Log("打开配置文件夹", "成功", folder);
                }
                Reply(id, new { });
            }
            catch (Exception ex) { logService.Log("打开配置文件夹", "失败", ex.Message); Error(id, ex.Message); }
        }

        // ---------------- 备份管理 ----------------

        BackupFolderInfo FindBackup(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            return fileSyncManager.GetBackupFolders(configManager.GetBackupPath())
                .FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        object BackupList()
        {
            string basePath = configManager.GetBackupPath();
            var list = fileSyncManager.GetBackupFolders(basePath);
            var remarks = configManager.GetBackupRemarks();
            var userRemarks = configManager.GetUserRemarks() ?? new Dictionary<string, string>();
            var items = new List<Dictionary<string, object>>();
            foreach (var b in list)
            {
                var o = new Dictionary<string, object>
                {
                    ["name"] = b.Name,
                    ["path"] = b.Path,
                    ["isFile"] = b.IsFile,
                    ["time"] = b.CreatedAt.ToString("yyyy-MM-dd HH:mm:ss"),
                    ["fileCount"] = b.FileCount,
                    ["remark"] = remarks.TryGetValue(b.Name, out var r) ? (r ?? "") : ""
                };
                if (b.IsFile)
                {
                    var um = Regex.Match(b.Name, @"^core_user_(\d+)");
                    var cm = Regex.Match(b.Name, @"^core_char_(\d+)");
                    if (um.Success)
                    {
                        string uid = um.Groups[1].Value;
                        o["kind"] = "user";
                        o["targetId"] = uid;
                        o["targetRemark"] = userRemarks.TryGetValue(uid, out var ur) ? (ur ?? "") : "";
                    }
                    else if (cm.Success)
                    {
                        string cid = cm.Groups[1].Value;
                        o["kind"] = "char";
                        o["targetId"] = cid;
                        o["targetName"] = CharacterCacheManager.GetCachedName(cid) ?? "";
                    }
                    else o["kind"] = "file";
                }
                else o["kind"] = "folder";
                items.Add(o);
            }
            return new Dictionary<string, object> { ["backupPath"] = basePath, ["backups"] = items };
        }

        void BackupSingleFile(int id, JsonElement data)
        {
            try
            {
                string fileName = Str(data, "fileName");
                string folder = configManager.Config.CachedPath ?? "";
                if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) { Error(id, "请先选择有效的EVE配置文件夹"); return; }
                if (string.IsNullOrEmpty(fileName) || fileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) { Error(id, "文件名无效"); return; }
                string full = Path.Combine(folder, fileName);
                if (!File.Exists(full)) { Error(id, "文件不存在：" + fileName); return; }
                var result = backupCore.BackupSingleFile(full, configManager.GetBackupPath());
                if (!result.Success) { logService.Log("备份单个文件", "失败", result.Message); Error(id, result.Message); return; }
                logService.Log("备份单个文件", "成功", Path.GetFileName(result.Path));
                Reply(id, new { path = result.Path, name = Path.GetFileName(result.Path) });
            }
            catch (Exception ex) { logService.Log("备份单个文件", "失败", ex.Message); Error(id, ex.Message); }
        }

        void BackupNow(int id)
        {
            try
            {
                string folder = configManager.Config.CachedPath ?? "";
                if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
                {
                    Error(id, "请先选择有效的EVE配置文件夹");
                    return;
                }
                logService.Log("备份", "开始", folder);
                var result = backupCore.BackupWholeFolder(folder,
                    bp => fileSyncManager.BackupFolder(folder, msg => logService.Log("备份", msg, ""), bp),
                    configManager.GetBackupPath());
                if (!result.Success) { logService.Log("备份", "失败", result.Message); Error(id, result.Message); return; }
                logService.Log("备份", "成功", result.Path);
                Reply(id, new { path = result.Path, name = Path.GetFileName(result.Path) });
            }
            catch (Exception ex) { logService.Log("备份", "失败", ex.Message); Error(id, ex.Message); }
        }

        void RestoreBackup(int id, JsonElement data)
        {
            try
            {
                string name = Str(data, "name");
                bool force = Bool(data, "force");
                var b = FindBackup(name);
                if (b == null) { logService.Log("还原备份", "失败", "备份不存在：" + name); Error(id, "备份不存在：" + name); return; }

                var item = new BackupItem { Name = b.Name, Path = b.Path, IsFile = b.IsFile, CreatedAt = b.CreatedAt };

                if (BackupCore.RequiresClientClosed(item) && EveClientGuard.IsClientRunning())
                {
                    if (!force) { logService.Log("还原备份", "等待关闭客户端", name); Reply(id, new { needCloseClient = true }); return; }
                    EveClientGuard.KillAllClients();
                    Thread.Sleep(1000);
                }

                string target = configManager.Config.CachedPath ?? "";
                if (string.IsNullOrEmpty(target) || !Directory.Exists(target))
                {
                    Error(id, "请先选择目标文件夹");
                    return;
                }

                var result = backupCore.Restore(item, target, (s, d) => fileSyncManager.CopyDirectory(s, d));
                if (!result.Success) { logService.Log("还原备份", "失败", result.Message); Error(id, result.Message); return; }
                logService.Log("还原备份", "成功", name + " → " + target);
                Reply(id, new { restored = true, name = name });
            }
            catch (Exception ex) { logService.Log("还原备份", "失败", ex.Message); Error(id, ex.Message); }
        }

        void DeleteBackup(int id, JsonElement data)
        {
            try
            {
                string name = Str(data, "name");
                var b = FindBackup(name);
                if (b == null) { logService.Log("删除备份", "失败", "备份不存在：" + name); Error(id, "备份不存在：" + name); return; }
                if (!RecycleBin.ShanChu(b.Path, out string error)) { logService.Log("删除备份", "失败", error); Error(id, error); return; }
                logService.Log("删除备份", "成功", "已移入回收站: " + name);
                configManager.RemoveBackupRemark(b.Name);
                configManager.FlushSave();
                Reply(id, new { deleted = true, name = name });
            }
            catch (Exception ex) { logService.Log("删除备份", "失败", ex.Message); Error(id, ex.Message); }
        }

        void DeleteAllBackups(int id)
        {
            try
            {
                int count = fileSyncManager.DeleteAllBackups(msg => logService.Log("删除备份", msg, ""), configManager.GetBackupPath());
                logService.Log("删除备份", "成功", $"删除了 {count} 个备份");
                if (count > 0)
                {
                    configManager.ClearBackupRemarks();
                    configManager.FlushSave();
                }
                Reply(id, new { deleted = count });
            }
            catch (Exception ex) { logService.Log("删除备份", "失败", ex.Message); Error(id, ex.Message); }
        }

        void SaveBackupRemark(int id, JsonElement data)
        {
            try
            {
                string name = Str(data, "name");
                string remark = Str(data, "remark");
                if (string.IsNullOrEmpty(name)) { Error(id, "缺少备份名"); return; }
                configManager.SaveBackupRemark(name, remark);
                configManager.FlushSave();
                logService.Log("备份备注", string.IsNullOrEmpty(remark.Trim()) ? "删除" : "更新", name + " → " + remark.Trim());
                Reply(id, new { saved = true, remark = remark.Trim() });
            }
            catch (Exception ex) { logService.Log("备份备注", "失败", ex.Message); Error(id, ex.Message); }
        }

        void ShowBackup(int id, JsonElement data)
        {
            try
            {
                string name = Str(data, "name");
                var b = FindBackup(name);
                if (b == null) { logService.Log("打开备份位置", "失败", "备份不存在：" + name); Error(id, "备份不存在：" + name); return; }
                string path = b.IsFile ? Path.GetDirectoryName(b.Path) : b.Path;
                Process.Start(new ProcessStartInfo { FileName = "explorer.exe", Arguments = "\"" + path + "\"", UseShellExecute = true });
                logService.Log("打开备份位置", "成功", name);
                Reply(id, new { shown = true });
            }
            catch (Exception ex) { logService.Log("打开备份位置", "失败", ex.Message); Error(id, ex.Message); }
        }

        async Task<Dictionary<string, int>> StatusAsync()
        {
            var result = new Dictionary<string, int>();
            foreach (var s in ServerInfo.All)
                result[s.StatusName] = await GetPlayersAsync(s.StatusUrl);
            return result;
        }

        async Task<int> GetPlayersAsync(string url)
        {
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, url);
                req.Headers.TryAddWithoutValidation("User-Agent", "EVEBox/1.0");
                req.Headers.TryAddWithoutValidation("Accept", "application/json");
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                using var resp = await http.SendAsync(req, cts.Token);
                if (!resp.IsSuccessStatusCode) return -1;
                string json = await resp.Content.ReadAsStringAsync();
                using var doc = JsonDocument.Parse(json);
                return doc.RootElement.TryGetProperty("players", out var p) ? p.GetInt32() : -1;
            }
            catch { return -1; }
        }
    }
}
